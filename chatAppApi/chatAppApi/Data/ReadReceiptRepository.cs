using Npgsql;
using chatAppApi.Models;

namespace chatAppApi.Data;

public class ReadReceiptRepository(NpgsqlDataSource db)
{
    public async Task<PeerStatusDto> UpsertCursorAsync(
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
        return new PeerStatusDto(reader.GetInt32(0), reader.GetInt32(1));
    }

    public async Task<PeerStatusDto> GetDmPeerStatusAsync(int peerUserId, int myUserId)
    {
        await using var cmd = db.CreateCommand(
            """
            SELECT last_delivered_message_id, last_read_message_id
            FROM chat_reads
            WHERE user_id = @other AND chat_type = 'dm' AND target_id = @me
            """);
        cmd.Parameters.AddWithValue("other", peerUserId);
        cmd.Parameters.AddWithValue("me", myUserId);

        await using var reader = await cmd.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) return new PeerStatusDto(0, 0);

        return new PeerStatusDto(reader.GetInt32(0), reader.GetInt32(1));
    }

    public async Task<List<RoomReceiptDto>> GetRoomReceiptsAsync(int roomId)
    {
        await using var cmd = db.CreateCommand(
            """
            SELECT cr.user_id, u.username, cr.last_delivered_message_id, cr.last_read_message_id
            FROM chat_reads cr
            JOIN room_members rm ON rm.room_id = cr.target_id AND rm.user_id = cr.user_id
            JOIN users u ON u.id = cr.user_id
            WHERE cr.chat_type = 'room' AND cr.target_id = @roomId
            ORDER BY u.username
            """);
        cmd.Parameters.AddWithValue("roomId", roomId);

        var receipts = new List<RoomReceiptDto>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            receipts.Add(new RoomReceiptDto(
                reader.GetInt32(0),
                reader.GetString(1),
                reader.GetInt32(2),
                reader.GetInt32(3)));
        }

        return receipts;
    }

    public async Task<List<(int SenderId, int MaxMessageId)>> GetUndeliveredDmsAsync(int userId)
    {
        await using var cmd = db.CreateCommand(
            """
            SELECT m.sender_id, MAX(m.id) AS max_id
            FROM messages m
            LEFT JOIN chat_reads cr
              ON cr.user_id = @userId AND cr.chat_type = 'dm' AND cr.target_id = m.sender_id
            WHERE m.receiver_id = @userId
            GROUP BY m.sender_id, cr.last_delivered_message_id
            HAVING MAX(m.id) > COALESCE(cr.last_delivered_message_id, 0)
            """);
        cmd.Parameters.AddWithValue("userId", userId);

        var pending = new List<(int, int)>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            pending.Add((reader.GetInt32(0), reader.GetInt32(1)));
        }

        return pending;
    }

    public async Task<List<(int RoomId, int MaxMessageId)>> GetUndeliveredRoomsAsync(int userId)
    {
        await using var cmd = db.CreateCommand(
            """
            SELECT rm.room_id, MAX(rm.id) AS max_id
            FROM room_messages rm
            JOIN room_members mem ON mem.room_id = rm.room_id AND mem.user_id = @userId
            LEFT JOIN chat_reads cr
              ON cr.user_id = @userId AND cr.chat_type = 'room' AND cr.target_id = rm.room_id
            WHERE rm.sender_id <> @userId
            GROUP BY rm.room_id, cr.last_delivered_message_id
            HAVING MAX(rm.id) > COALESCE(cr.last_delivered_message_id, 0)
            """);
        cmd.Parameters.AddWithValue("userId", userId);

        var pending = new List<(int, int)>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            pending.Add((reader.GetInt32(0), reader.GetInt32(1)));
        }

        return pending;
    }
}
