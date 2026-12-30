using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.FileProviders;
using Npgsql;
using chatAppApi.Data;
using chatAppApi.Endpoints;
using chatAppApi.Hubs;
using chatAppApi.Models;
using chatAppApi.Services;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("ChatAppPostgres")
    ?? throw new InvalidOperationException(
        "Missing ConnectionStrings:ChatAppPostgres. Set it via dotnet user-secrets or environment variables.");

var storage = new StoragePaths(builder.Configuration, builder.Environment);

if (!string.IsNullOrEmpty(storage.DataProtectionKeysDir))
{
    builder.Services.AddDataProtection()
        .PersistKeysToFileSystem(new DirectoryInfo(storage.DataProtectionKeysDir));
}

builder.Services.AddSignalR();

builder.Services.AddSingleton(storage);
builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
builder.Services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();
builder.Services.AddSingleton<PresenceTracker>();
builder.Services.AddSingleton<UserRepository>();
builder.Services.AddSingleton<MessageRepository>();
builder.Services.AddSingleton<RoomRepository>();
builder.Services.AddSingleton<ReadReceiptRepository>();
builder.Services.AddSingleton<ProfileRepository>();

// In Production behind Azure's HTTPS proxy, require Secure cookies.
// Use SameSite=None only when serving the frontend from a separate cross-site origin.
var configuredCorsOrigin = builder.Configuration["Cors:AllowedOrigin"];
var isCrossSiteProd = !builder.Environment.IsDevelopment() && !string.IsNullOrWhiteSpace(configuredCorsOrigin);

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = isCrossSiteProd ? SameSiteMode.None : SameSiteMode.Lax;
        options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
            ? CookieSecurePolicy.SameAsRequest
            : CookieSecurePolicy.Always;
        options.Events.OnRedirectToLogin = ctx =>
        {
            ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
    });
builder.Services.AddAuthorization();

var allowedOrigin = configuredCorsOrigin ?? "http://localhost:5173";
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

// Respect X-Forwarded-For / X-Forwarded-Proto headers from Azure's reverse proxy
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

var app = builder.Build();

// Ensure Postgres tables and indexes exist on fresh deployments (Azure or local)
await DatabaseInitializer.InitializeAsync(app.Services.GetRequiredService<NpgsqlDataSource>());

app.UseForwardedHeaders();

// Serve built React frontend from wwwroot when bundled for single-origin deployment
var webRoot = Path.Combine(app.Environment.ContentRootPath, "wwwroot");
Directory.CreateDirectory(webRoot);
app.UseDefaultFiles();
app.UseStaticFiles();

// Serve user-uploaded avatars from persistent storage
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(storage.UploadsRoot),
    RequestPath = "/uploads"
});

app.UseRouting();
app.UseCors("CorsPolicy");
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapHub<ChatHub>("/chatHub");
app.MapAuthEndpoints();
app.MapProfileEndpoints();
app.MapChatEndpoints();
app.MapRoomEndpoints();

if (File.Exists(Path.Combine(webRoot, "index.html")))
{
    app.MapFallbackToFile("index.html");
}

app.Run();
