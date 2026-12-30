using Npgsql;
using chatAppApi.Models;

namespace chatAppApi.Data;

public class UserRepository(NpgsqlDataSource db)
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
                   ) AS unread_count
            FROM users u
            LEFT JOIN chat_reads cr
              ON cr.user_id = @me AND cr.chat_type = 'dm' AND cr.target_id = u.id
            WHERE u.id <> @me
            ORDER BY u.username
            """);
        cmd.Parameters.AddWithValue("me", myUserId);

        var users = new List<UserSummary>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            users.Add(new UserSummary(
                reader.GetInt32(0),
                reader.GetString(1),
                reader.GetInt32(2)));
        }

        return users;
    }
}
