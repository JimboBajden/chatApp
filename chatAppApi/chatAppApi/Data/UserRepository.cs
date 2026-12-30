using Npgsql;
using chatAppApi.Models;
using chatAppApi.Services;

namespace chatAppApi.Data;

public class UserRepository(NpgsqlDataSource db, PresenceTracker presence)
{
    public async Task<bool> CreateUserAsync(string username, string hashedPassword)
    {
        await using var cmd = db.CreateCommand(
            "INSERT INTO users (username, password) VALUES (@username, @password)");
        cmd.Parameters.AddWithValue("username", username);
        cmd.Parameters.AddWithValue("password", hashedPassword);

        try
        {
            await cmd.ExecuteNonQueryAsync();
            return true;
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            return false;
        }
    }

    public async Task<User?> FindByUsernameAsync(string username)
    {
        await using var cmd = db.CreateCommand(
            "SELECT id, username, password FROM users WHERE username = @username");
        cmd.Parameters.AddWithValue("username", username);

        await using var reader = await cmd.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) return null;

        return new User
        {
            Id = reader.GetInt32(0),
            Username = reader.GetString(1),
            Password = reader.GetString(2)
        };
    }

    public async Task<List<UserSummary>> GetOtherUsersWithUnreadAsync(int myUserId)
    {
        await using var cmd = db.CreateCommand(
            """
            SELECT u.id, u.username,
                   (
                       SELECT COUNT(*)::int
                       FROM messages m
                       WHERE m.sender_id = u.id
                         AND m.receiver_id = @me
                         AND m.id > COALESCE(cr.last_read_message_id, 0)
                   ) AS unread_count,
                   p.avatar_url,
                   COALESCE(p.bio, ''),
                   COALESCE(p.status_text, ''),
                   COALESCE(p.presence, 'online'),
                   p.last_seen_at
            FROM users u
            LEFT JOIN chat_reads cr
              ON cr.user_id = @me AND cr.chat_type = 'dm' AND cr.target_id = u.id
            LEFT JOIN user_profiles p
              ON p.user_id = u.id
            WHERE u.id <> @me
            ORDER BY u.username
            """);
        cmd.Parameters.AddWithValue("me", myUserId);

        var users = new List<UserSummary>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var id = reader.GetInt32(0);
            var dbPresence = reader.GetString(6);
            users.Add(new UserSummary(
                Id: id,
                Username: reader.GetString(1),
                UnreadCount: reader.GetInt32(2),
                AvatarUrl: reader.IsDBNull(3) ? null : reader.GetString(3),
                Bio: reader.GetString(4),
                StatusText: reader.GetString(5),
                Presence: presence.GetVisibleStatus(id, dbPresence),
                LastSeenAt: reader.IsDBNull(7) ? null : reader.GetDateTime(7)));
        }

        return users;
    }
}
