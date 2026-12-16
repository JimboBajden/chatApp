using System.Collections.Concurrent;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Npgsql;

namespace chatAppApi.Hubs;

[Authorize]
public class ChatHub(NpgsqlDataSource db) : Hub
{
    private static readonly ConcurrentDictionary<int, int> OnlineUsers = new();

    public async Task SendMessage(string message)
    {
        if (string.IsNullOrWhiteSpace(message)) return;
        var senderUsername = Context.User!.Identity!.Name!;
        await Clients.All.SendAsync("ReceiveMessage", senderUsername, message.Trim());
    }

    public async Task SendDirectMessage(int recipientId, string message)
    {
        if (string.IsNullOrWhiteSpace(message)) return;

        var senderId = int.Parse(Context.UserIdentifier!);
        var senderUsername = Context.User!.Identity!.Name!;
        var text = message.Trim();

        await using var cmd = db.CreateCommand(
            """
            INSERT INTO messages (sender_id, receiver_id, message_text)
            VALUES (@senderId, @recipientId, @text)
            RETURNING id, sent_at
            """);
        cmd.Parameters.AddWithValue("senderId", senderId);
        cmd.Parameters.AddWithValue("recipientId", recipientId);
        cmd.Parameters.AddWithValue("text", text);

        await using var reader = await cmd.ExecuteReaderAsync();
        await reader.ReadAsync();
        var id = reader.GetInt32(0);
        var sentAt = reader.GetDateTime(1);

        var payload = new
        {
            id,
            senderId,
            senderUsername,
            receiverId = recipientId,
            text,
            sentAt
        };

        await Clients.User(recipientId.ToString()).SendAsync("ReceiveDirectMessage", payload);
        if (recipientId != senderId)
        {
            await Clients.User(senderId.ToString()).SendAsync("ReceiveDirectMessage", payload);
        }
    }

    public async Task JoinRoom(int roomId)
    {
        var userId = int.Parse(Context.UserIdentifier!);

        await using var checkCmd = db.CreateCommand("SELECT 1 FROM rooms WHERE id = @roomId");
        checkCmd.Parameters.AddWithValue("roomId", roomId);
        if (await checkCmd.ExecuteScalarAsync() is null) return;

        await using var insertCmd = db.CreateCommand(
            """
            INSERT INTO room_members (room_id, user_id)
            VALUES (@roomId, @userId)
            ON CONFLICT DO NOTHING
            """);
        insertCmd.Parameters.AddWithValue("roomId", roomId);
        insertCmd.Parameters.AddWithValue("userId", userId);
        await insertCmd.ExecuteNonQueryAsync();

        await Groups.AddToGroupAsync(Context.ConnectionId, $"room:{roomId}");
    }

    public async Task SendRoomMessage(int roomId, string message)
    {
        if (string.IsNullOrWhiteSpace(message)) return;

        var senderId = int.Parse(Context.UserIdentifier!);
        var senderUsername = Context.User!.Identity!.Name!;
        var text = message.Trim();

        await using var memberCmd = db.CreateCommand(
            "SELECT 1 FROM room_members WHERE room_id = @roomId AND user_id = @userId");
        memberCmd.Parameters.AddWithValue("roomId", roomId);
        memberCmd.Parameters.AddWithValue("userId", senderId);
        if (await memberCmd.ExecuteScalarAsync() is null) return;

        await using var cmd = db.CreateCommand(
            """
            INSERT INTO room_messages (room_id, sender_id, message_text)
            VALUES (@roomId, @senderId, @text)
            RETURNING id, sent_at
            """);
        cmd.Parameters.AddWithValue("roomId", roomId);
        cmd.Parameters.AddWithValue("senderId", senderId);
        cmd.Parameters.AddWithValue("text", text);

        await using var reader = await cmd.ExecuteReaderAsync();
        await reader.ReadAsync();
        var id = reader.GetInt32(0);
        var sentAt = reader.GetDateTime(1);

        var payload = new
        {
            id,
            roomId,
            senderId,
            senderUsername,
            text,
            sentAt
        };

        await Clients.Group($"room:{roomId}").SendAsync("ReceiveRoomMessage", payload);
    }

    public override async Task OnConnectedAsync()
    {
        var userId = int.Parse(Context.UserIdentifier!);
        OnlineUsers.AddOrUpdate(userId, 1, (_, count) => count + 1);

        // Re-subscribe this connection to all rooms the user belongs to
        await using var cmd = db.CreateCommand(
            "SELECT room_id FROM room_members WHERE user_id = @userId");
        cmd.Parameters.AddWithValue("userId", userId);
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var roomId = reader.GetInt32(0);
            await Groups.AddToGroupAsync(Context.ConnectionId, $"room:{roomId}");
        }

        await Clients.All.SendAsync("OnlineUsersChanged", OnlineUsers.Keys.ToArray());
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var userId = int.Parse(Context.UserIdentifier!);
        OnlineUsers.AddOrUpdate(userId, 0, (_, count) => count - 1);
        if (OnlineUsers.TryGetValue(userId, out var remaining) && remaining <= 0)
        {
            OnlineUsers.TryRemove(userId, out _);
        }
        await Clients.All.SendAsync("OnlineUsersChanged", OnlineUsers.Keys.ToArray());
        await base.OnDisconnectedAsync(exception);
    }
}
