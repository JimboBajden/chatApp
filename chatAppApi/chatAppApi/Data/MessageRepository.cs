using Npgsql;
using chatAppApi.Models;

namespace chatAppApi.Data;

public class MessageRepository(NpgsqlDataSource db)
{
    public async Task<DirectMessageDto> InsertDirectMessageAsync(
        int senderId,
        string senderUsername,
        string? senderAvatarUrl,
        int recipientId,
        string text)
    {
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

        return new DirectMessageDto(
            Id: reader.GetInt32(0),
            SenderId: senderId,
            SenderUsername: senderUsername,
            SenderAvatarUrl: senderAvatarUrl,
            ReceiverId: recipientId,
            Text: text,
            SentAt: reader.GetDateTime(1));
    }

    public async Task<List<DirectMessageDto>> GetDirectMessagesAsync(int myUserId, int otherUserId)
    {
        await using var cmd = db.CreateCommand(
            """
            SELECT m.id, m.sender_id, u.username, p.avatar_url, m.receiver_id, m.message_text, m.sent_at
            FROM messages m
            JOIN users u ON u.id = m.sender_id
            LEFT JOIN user_profiles p ON p.user_id = m.sender_id
            WHERE (m.sender_id = @me AND m.receiver_id = @other)
               OR (m.sender_id = @other AND m.receiver_id = @me)
            ORDER BY m.sent_at ASC, m.id ASC
            """);
        cmd.Parameters.AddWithValue("me", myUserId);
        cmd.Parameters.AddWithValue("other", otherUserId);

        var messages = new List<DirectMessageDto>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            messages.Add(new DirectMessageDto(
                Id: reader.GetInt32(0),
                SenderId: reader.GetInt32(1),
                SenderUsername: reader.GetString(2),
                SenderAvatarUrl: reader.IsDBNull(3) ? null : reader.GetString(3),
                ReceiverId: reader.GetInt32(4),
                Text: reader.GetString(5),
                SentAt: reader.GetDateTime(6)));
        }

        return messages;
    }
}
