using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Npgsql;
using chatAppApi.Hubs;
using chatAppApi.Models;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSignalR();

var connectionString = builder.Configuration.GetConnectionString("ChatAppPostgres")
    ?? throw new InvalidOperationException("Missing ConnectionStrings:ChatAppPostgres. Set it via dotnet user-secrets or environment variables.");

builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
builder.Services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Events.OnRedirectToLogin = ctx =>
        {
            ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
    });
builder.Services.AddAuthorization();



var allowedOrigin = builder.Configuration["Cors:AllowedOrigin"] ?? "http://localhost:5173";

builder.Services.AddCors(options =>
{
    options.AddPolicy("CorsPolicy", policy =>
    {
        policy
            .WithOrigins(allowedOrigin)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});

var app = builder.Build();

app.UseRouting();

app.UseCors("CorsPolicy");

app.UseAuthentication();
app.UseAuthorization();

app.MapHub<ChatHub>("/chatHub");

app.MapPost("/register", async (AuthRequest request, NpgsqlDataSource db, IPasswordHasher<User> passwordHasher) =>
    {
        var username = request.Username.Trim();
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(request.Password))
        {
            return Results.BadRequest("Username and password are required.");
        }

        var hashedPassword = passwordHasher.HashPassword(new User { Username = username }, request.Password);
        await using var cmd = db.CreateCommand("INSERT INTO users (username, password) VALUES (@username, @password)");
        cmd.Parameters.AddWithValue("username", username);
        cmd.Parameters.AddWithValue("password", hashedPassword);

        try
        {
            await cmd.ExecuteNonQueryAsync();
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            return Results.Conflict("Username already taken.");
        }

        return Results.Ok();
    });

app.MapPost("/login", async (AuthRequest request, NpgsqlDataSource db, IPasswordHasher<User> passwordHasher, HttpContext httpContext) =>
    {
        var username = request.Username.Trim();
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(request.Password))
        {
            return Results.BadRequest("Username and password are required.");
        }
        await using var cmd = db.CreateCommand("SELECT id, password FROM users WHERE username = @username");
        cmd.Parameters.AddWithValue("username", username);
        await using var reader = await cmd.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            return Results.Unauthorized();
        }
        var userId = reader.GetInt32(0);
        var storedHashedPassword = reader.GetString(1);
        var verificationResult = passwordHasher.VerifyHashedPassword(new User { Id = userId, Username = username }, storedHashedPassword, request.Password);
        if (verificationResult == PasswordVerificationResult.Failed)
        {
            return Results.Unauthorized();
        }

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
            new Claim(ClaimTypes.Name, username)
        };
        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        var principal = new ClaimsPrincipal(identity);
        await httpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal);

        return Results.Ok(new { id = userId, username });
    });

app.MapPost("/logout", async (HttpContext httpContext) =>
    {
        await httpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return Results.Ok();
    });

app.MapGet("/me", (ClaimsPrincipal user) =>
    {
        var id = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var username = user.Identity?.Name;
        return Results.Ok(new { id, username });
    }).RequireAuthorization();

app.MapGet("/users", async (ClaimsPrincipal user, NpgsqlDataSource db) =>
    {
        var myId = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await using var cmd = db.CreateCommand(
            """
            SELECT u.id, u.username,
                   (
                       SELECT COUNT(*)::int
                       FROM messages m
                       WHERE m.sender_id = u.id
                         AND m.receiver_id = @me
                         AND m.id > COALESCE(cr.last_read_message_id, 0)
                   ) AS unread_count
            FROM users u
            LEFT JOIN chat_reads cr
              ON cr.user_id = @me AND cr.chat_type = 'dm' AND cr.target_id = u.id
            WHERE u.id <> @me
            ORDER BY u.username
            """);
        cmd.Parameters.AddWithValue("me", myId);

        var users = new List<object>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            users.Add(new
            {
                id = reader.GetInt32(0),
                username = reader.GetString(1),
                unreadCount = reader.GetInt32(2)
            });
        }

        return Results.Ok(users);
    }).RequireAuthorization();

app.MapGet("/messages/{otherUserId:int}", async (int otherUserId, ClaimsPrincipal user, NpgsqlDataSource db) =>
    {
        var myId = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await using var cmd = db.CreateCommand(
            """
            SELECT m.id, m.sender_id, u.username, m.receiver_id, m.message_text, m.sent_at
            FROM messages m
            JOIN users u ON u.id = m.sender_id
            WHERE (m.sender_id = @me AND m.receiver_id = @other)
               OR (m.sender_id = @other AND m.receiver_id = @me)
            ORDER BY m.sent_at ASC, m.id ASC
            """);
        cmd.Parameters.AddWithValue("me", myId);
        cmd.Parameters.AddWithValue("other", otherUserId);

        var messages = new List<object>();
        await using (var reader = await cmd.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                messages.Add(new
                {
                    id = reader.GetInt32(0),
                    senderId = reader.GetInt32(1),
                    senderUsername = reader.GetString(2),
                    receiverId = reader.GetInt32(3),
                    text = reader.GetString(4),
                    sentAt = reader.GetDateTime(5)
                });
            }
        }

        int peerDeliveredId = 0;
        int peerReadId = 0;
        await using (var statusCmd = db.CreateCommand(
            """
            SELECT last_delivered_message_id, last_read_message_id
            FROM chat_reads
            WHERE user_id = @other AND chat_type = 'dm' AND target_id = @me
            """))
        {
            statusCmd.Parameters.AddWithValue("other", otherUserId);
            statusCmd.Parameters.AddWithValue("me", myId);
            await using var statusReader = await statusCmd.ExecuteReaderAsync();
            if (await statusReader.ReadAsync())
            {
                peerDeliveredId = statusReader.GetInt32(0);
                peerReadId = statusReader.GetInt32(1);
            }
        }

        return Results.Ok(new
        {
            messages,
            peerStatus = new
            {
                lastDeliveredMessageId = peerDeliveredId,
                lastReadMessageId = peerReadId
            }
        });
    }).RequireAuthorization();

app.MapGet("/rooms", async (ClaimsPrincipal user, NpgsqlDataSource db) =>
    {
        var myId = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await using var cmd = db.CreateCommand(
            """
            SELECT r.id, r.name,
                   EXISTS (SELECT 1 FROM room_members rm WHERE rm.room_id = r.id AND rm.user_id = @me) AS is_member,
                   CASE
                       WHEN EXISTS (SELECT 1 FROM room_members rm WHERE rm.room_id = r.id AND rm.user_id = @me) THEN
                           (
                               SELECT COUNT(*)::int
                               FROM room_messages msg
                               WHERE msg.room_id = r.id
                                 AND msg.sender_id <> @me
                                 AND msg.id > COALESCE(cr.last_read_message_id, 0)
                           )
                       ELSE 0
                   END AS unread_count
            FROM rooms r
            LEFT JOIN chat_reads cr
              ON cr.user_id = @me AND cr.chat_type = 'room' AND cr.target_id = r.id
            ORDER BY r.name ASC
            """);
        cmd.Parameters.AddWithValue("me", myId);

        var rooms = new List<object>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            rooms.Add(new
            {
                id = reader.GetInt32(0),
                name = reader.GetString(1),
                isMember = reader.GetBoolean(2),
                unreadCount = reader.GetInt32(3)
            });
        }

        return Results.Ok(rooms);
    }).RequireAuthorization();

app.MapPost("/rooms", async (CreateRoomRequest request, ClaimsPrincipal user, NpgsqlDataSource db, IHubContext<ChatHub> hubContext) =>
    {
        var name = request.Name.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            return Results.BadRequest("Room name is required.");
        }

        var myId = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);

        int roomId;
        try
        {
            await using var cmd = db.CreateCommand(
                "INSERT INTO rooms (name, created_by) VALUES (@name, @me) RETURNING id");
            cmd.Parameters.AddWithValue("name", name);
            cmd.Parameters.AddWithValue("me", myId);
            roomId = (int)(await cmd.ExecuteScalarAsync())!;
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            return Results.Conflict("A room with that name already exists.");
        }

        await using var memberCmd = db.CreateCommand(
            "INSERT INTO room_members (room_id, user_id) VALUES (@roomId, @me) ON CONFLICT DO NOTHING");
        memberCmd.Parameters.AddWithValue("roomId", roomId);
        memberCmd.Parameters.AddWithValue("me", myId);
        await memberCmd.ExecuteNonQueryAsync();

        await hubContext.Clients.All.SendAsync("RoomsChanged");

        return Results.Ok(new { id = roomId, name, isMember = true, unreadCount = 0 });
    }).RequireAuthorization();

app.MapGet("/rooms/{roomId:int}/messages", async (int roomId, ClaimsPrincipal user, NpgsqlDataSource db) =>
    {
        var myId = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);

        await using var memberCmd = db.CreateCommand(
            "SELECT 1 FROM room_members WHERE room_id = @roomId AND user_id = @me");
        memberCmd.Parameters.AddWithValue("roomId", roomId);
        memberCmd.Parameters.AddWithValue("me", myId);
        if (await memberCmd.ExecuteScalarAsync() is null)
        {
            return Results.Forbid();
        }

        await using var cmd = db.CreateCommand(
            """
            SELECT rm.id, rm.room_id, rm.sender_id, u.username, rm.message_text, rm.sent_at
            FROM room_messages rm
            JOIN users u ON u.id = rm.sender_id
            WHERE rm.room_id = @roomId
            ORDER BY rm.sent_at ASC, rm.id ASC
            """);
        cmd.Parameters.AddWithValue("roomId", roomId);

        var messages = new List<object>();
        await using (var reader = await cmd.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                messages.Add(new
                {
                    id = reader.GetInt32(0),
                    roomId = reader.GetInt32(1),
                    senderId = reader.GetInt32(2),
                    senderUsername = reader.GetString(3),
                    text = reader.GetString(4),
                    sentAt = reader.GetDateTime(5)
                });
            }
        }

        var readReceipts = new List<object>();
        await using (var receiptCmd = db.CreateCommand(
            """
            SELECT cr.user_id, u.username, cr.last_delivered_message_id, cr.last_read_message_id
            FROM chat_reads cr
            JOIN users u ON u.id = cr.user_id
            WHERE cr.chat_type = 'room' AND cr.target_id = @roomId
            ORDER BY u.username
            """))
        {
            receiptCmd.Parameters.AddWithValue("roomId", roomId);
            await using var receiptReader = await receiptCmd.ExecuteReaderAsync();
            while (await receiptReader.ReadAsync())
            {
                readReceipts.Add(new
                {
                    userId = receiptReader.GetInt32(0),
                    username = receiptReader.GetString(1),
                    lastDeliveredMessageId = receiptReader.GetInt32(2),
                    lastReadMessageId = receiptReader.GetInt32(3)
                });
            }
        }

        return Results.Ok(new { messages, readReceipts });
    }).RequireAuthorization();

app.Run();
record AuthRequest(string Username, string Password);
record CreateRoomRequest(string Name);