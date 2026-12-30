using Npgsql;
using chatAppApi.Models;

namespace chatAppApi.Data;

public class RoomRepository(NpgsqlDataSource db)
{
    public async Task<List<RoomSummary>> GetRoomsForUserAsync(int myUserId)
    {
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
        cmd.Parameters.AddWithValue("me", myUserId);

        var rooms = new List<RoomSummary>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            rooms.Add(new RoomSummary(
                reader.GetInt32(0),
                reader.GetString(1),
                reader.GetBoolean(2),
                reader.GetInt32(3)));
        }

        return rooms;
    }

    public async Task<RoomSummary?> CreateRoomAsync(string name, int creatorUserId)
    {
        int roomId;
        try
        {
            await using var cmd = db.CreateCommand(
                "INSERT INTO rooms (name, created_by) VALUES (@name, @me) RETURNING id");
            cmd.Parameters.AddWithValue("name", name);
            cmd.Parameters.AddWithValue("me", creatorUserId);
            roomId = (int)(await cmd.ExecuteScalarAsync())!;
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            return null;
        }

        await AddMemberAsync(roomId, creatorUserId);
        return new RoomSummary(roomId, name, IsMember: true, UnreadCount: 0);
    }

    public async Task<bool> RoomExistsAsync(int roomId)
    {
        await using var cmd = db.CreateCommand("SELECT 1 FROM rooms WHERE id = @roomId");
        cmd.Parameters.AddWithValue("roomId", roomId);
        return await cmd.ExecuteScalarAsync() is not null;
    }

    public async Task<bool> IsMemberAsync(int roomId, int userId)
    {
        await using var cmd = db.CreateCommand(
            "SELECT 1 FROM room_members WHERE room_id = @roomId AND user_id = @userId");
        cmd.Parameters.AddWithValue("roomId", roomId);
        cmd.Parameters.AddWithValue("userId", userId);
        return await cmd.ExecuteScalarAsync() is not null;
    }

    public async Task AddMemberAsync(int roomId, int userId)
    {
        await using var cmd = db.CreateCommand(
            """
            INSERT INTO room_members (room_id, user_id)
            VALUES (@roomId, @userId)
            ON CONFLICT DO NOTHING
            """);
        cmd.Parameters.AddWithValue("roomId", roomId);
        cmd.Parameters.AddWithValue("userId", userId);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<List<int>> GetMemberRoomIdsAsync(int userId)
    {
        await using var cmd = db.CreateCommand(
            "SELECT room_id FROM room_members WHERE user_id = @userId");
        cmd.Parameters.AddWithValue("userId", userId);

        var roomIds = new List<int>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            roomIds.Add(reader.GetInt32(0));
        }

        return roomIds;
    }

    public async Task<List<RoomMemberDto>> GetRoomMembersAsync(int roomId)
    {
        await using var cmd = db.CreateCommand(
            """
            SELECT u.id, u.username
            FROM room_members rm
            JOIN users u ON u.id = rm.user_id
            WHERE rm.room_id = @roomId
            ORDER BY u.username ASC
            """);
        cmd.Parameters.AddWithValue("roomId", roomId);

        var members = new List<RoomMemberDto>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            members.Add(new RoomMemberDto(
                reader.GetInt32(0),
                reader.GetString(1)));
        }

        return members;
    }

    public async Task<RoomMessageDto> InsertRoomMessageAsync(
        int roomId,
        int senderId,
        string senderUsername,
        string text)
    {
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

        return new RoomMessageDto(
            Id: reader.GetInt32(0),
            RoomId: roomId,
            SenderId: senderId,
            SenderUsername: senderUsername,
            Text: text,
            SentAt: reader.GetDateTime(1));
    }

    public async Task<List<RoomMessageDto>> GetRoomMessagesAsync(int roomId)
    {
        await using var cmd = db.CreateCommand(
            """
            SELECT rm.id, rm.room_id, rm.sender_id, u.username, rm.message_text, rm.sent_at
            FROM room_messages rm
            JOIN users u ON u.id = rm.sender_id
            WHERE rm.room_id = @roomId
            ORDER BY rm.sent_at ASC, rm.id ASC
            """);
        cmd.Parameters.AddWithValue("roomId", roomId);

        var messages = new List<RoomMessageDto>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            messages.Add(new RoomMessageDto(
                reader.GetInt32(0),
                reader.GetInt32(1),
                reader.GetInt32(2),
                reader.GetString(3),
                reader.GetString(4),
                reader.GetDateTime(5)));
        }

        return messages;
    }
}
