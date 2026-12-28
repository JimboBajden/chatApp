using System.Collections.Concurrent;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Npgsql;

namespace chatAppApi.Hubs;

[Authorize]
public class ChatHub(NpgsqlDataSource db) : Hub
{
    private static readonly ConcurrentDictionary<int, int> OnlineUsers = new();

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

        // Sender has inherently seen their own message
        await UpsertCursorAsync(senderId, "dm", recipientId, id, id);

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

        // Sender has inherently seen their own message
        await UpsertCursorAsync(senderId, "room", roomId, id, id);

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

    public async Task MarkDelivered(string chatType, int targetId, int messageId)
    {
        if ((chatType != "dm" && chatType != "room") || messageId <= 0) return;

        var userId = int.Parse(Context.UserIdentifier!);
        var username = Context.User!.Identity!.Name!;

        var (deliveredId, readId) = await UpsertCursorAsync(userId, chatType, targetId, messageId, 0);
        await BroadcastStatusAsync(chatType, targetId, userId, username, deliveredId, readId, includeSelf: false);
    }

    public async Task MarkRead(string chatType, int targetId, int messageId)
    {
        if ((chatType != "dm" && chatType != "room") || messageId <= 0) return;

        var userId = int.Parse(Context.UserIdentifier!);
        var username = Context.User!.Identity!.Name!;

        var (deliveredId, readId) = await UpsertCursorAsync(userId, chatType, targetId, messageId, messageId);
        await BroadcastStatusAsync(chatType, targetId, userId, username, deliveredId, readId, includeSelf: true);
    }

    public override async Task OnConnectedAsync()
    {
        var userId = int.Parse(Context.UserIdentifier!);
        var username = Context.User!.Identity!.Name!;
        OnlineUsers.AddOrUpdate(userId, 1, (_, count) => count + 1);

        // Re-subscribe this connection to all rooms the user belongs to
        var roomIds = new List<int>();
        await using (var cmd = db.CreateCommand(
            "SELECT room_id FROM room_members WHERE user_id = @userId"))
        {
            cmd.Parameters.AddWithValue("userId", userId);
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                roomIds.Add(reader.GetInt32(0));
            }
        }

        foreach (var roomId in roomIds)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, $"room:{roomId}");
        }

        // Mark any offline DMs sent to this user as delivered now that they're connected
        var pendingDms = new List<(int SenderId, int MaxMessageId)>();
        await using (var dmCmd = db.CreateCommand(
            """
            SELECT m.sender_id, MAX(m.id) AS max_id
            FROM messages m
            LEFT JOIN chat_reads cr
              ON cr.user_id = @userId AND cr.chat_type = 'dm' AND cr.target_id = m.sender_id
            WHERE m.receiver_id = @userId
            GROUP BY m.sender_id, cr.last_delivered_message_id
            HAVING MAX(m.id) > COALESCE(cr.last_delivered_message_id, 0)
            """))
        {
            dmCmd.Parameters.AddWithValue("userId", userId);
            await using var reader = await dmCmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                pendingDms.Add((reader.GetInt32(0), reader.GetInt32(1)));
            }
        }

        foreach (var (senderId, maxId) in pendingDms)
        {
            var (deliveredId, readId) = await UpsertCursorAsync(userId, "dm", senderId, maxId, 0);
            await BroadcastStatusAsync("dm", senderId, userId, username, deliveredId, readId, includeSelf: false);
        }

        // Mark any offline room messages in this user's rooms as delivered
        var pendingRooms = new List<(int RoomId, int MaxMessageId)>();
        await using (var roomCmd = db.CreateCommand(
            """
            SELECT rm.room_id, MAX(rm.id) AS max_id
            FROM room_messages rm
            JOIN room_members mem ON mem.room_id = rm.room_id AND mem.user_id = @userId
            LEFT JOIN chat_reads cr
              ON cr.user_id = @userId AND cr.chat_type = 'room' AND cr.target_id = rm.room_id
            WHERE rm.sender_id <> @userId
            GROUP BY rm.room_id, cr.last_delivered_message_id
            HAVING MAX(rm.id) > COALESCE(cr.last_delivered_message_id, 0)
            """))
        {
            roomCmd.Parameters.AddWithValue("userId", userId);
            await using var reader = await roomCmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                pendingRooms.Add((reader.GetInt32(0), reader.GetInt32(1)));
            }
        }

        foreach (var (roomId, maxId) in pendingRooms)
        {
            var (deliveredId, readId) = await UpsertCursorAsync(userId, "room", roomId, maxId, 0);
            await BroadcastStatusAsync("room", roomId, userId, username, deliveredId, readId, includeSelf: false);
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

    private async Task<(int DeliveredId, int ReadId)> UpsertCursorAsync(
        int userId,
        string chatType,
        int targetId,
        int deliveredMessageId,
        int readMessageId)
    {
        await using var cmd = db.CreateCommand(
            """
            INSERT INTO chat_reads (user_id, chat_type, target_id, last_delivered_message_id, last_read_message_id)
            VALUES (@userId, @chatType, @targetId, @deliveredId, @readId)
            ON CONFLICT (user_id, chat_type, target_id)
            DO UPDATE SET
                last_delivered_message_id = GREATEST(chat_reads.last_delivered_message_id, EXCLUDED.last_delivered_message_id),
                last_read_message_id = GREATEST(chat_reads.last_read_message_id, EXCLUDED.last_read_message_id)
            RETURNING last_delivered_message_id, last_read_message_id
            """);
        cmd.Parameters.AddWithValue("userId", userId);
        cmd.Parameters.AddWithValue("chatType", chatType);
        cmd.Parameters.AddWithValue("targetId", targetId);
        cmd.Parameters.AddWithValue("deliveredId", deliveredMessageId);
        cmd.Parameters.AddWithValue("readId", readMessageId);

        await using var reader = await cmd.ExecuteReaderAsync();
        await reader.ReadAsync();
        return (reader.GetInt32(0), reader.GetInt32(1));
    }

    private async Task BroadcastStatusAsync(
        string chatType,
        int targetId,
        int userId,
        string username,
        int lastDeliveredMessageId,
        int lastReadMessageId,
        bool includeSelf)
    {
        var status = new
        {
            chatType,
            targetId,
            userId,
            username,
            lastDeliveredMessageId,
            lastReadMessageId
        };

        if (chatType == "dm")
        {
            await Clients.User(targetId.ToString()).SendAsync("ChatStatusUpdated", status);
            if (includeSelf && targetId != userId)
            {
                await Clients.User(userId.ToString()).SendAsync("ChatStatusUpdated", status);
            }
        }
        else
        {
            await Clients.Group($"room:{targetId}").SendAsync("ChatStatusUpdated", status);
        }
    }
}
