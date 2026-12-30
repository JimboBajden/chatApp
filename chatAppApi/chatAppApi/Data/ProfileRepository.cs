using Npgsql;
using chatAppApi.Models;

namespace chatAppApi.Data;

public class ProfileRepository(NpgsqlDataSource db)
{
    public static readonly HashSet<string> ValidPresences =
        ["online", "idle", "dnd", "invisible"];

    public async Task<UserProfileDto?> GetProfileAsync(int userId)
    {
        await using var cmd = db.CreateCommand(
            """
            SELECT u.id, u.username, p.avatar_url,
                   COALESCE(p.bio, ''),
                   COALESCE(p.status_text, ''),
                   COALESCE(p.presence, 'online'),
                   p.last_seen_at
            FROM users u
            LEFT JOIN user_profiles p ON p.user_id = u.id
            WHERE u.id = @userId
            """);
        cmd.Parameters.AddWithValue("userId", userId);

        await using var reader = await cmd.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) return null;

        return new UserProfileDto(
            Id: reader.GetInt32(0),
            Username: reader.GetString(1),
            AvatarUrl: reader.IsDBNull(2) ? null : reader.GetString(2),
            Bio: reader.GetString(3),
            StatusText: reader.GetString(4),
            Presence: reader.GetString(5),
            LastSeenAt: reader.IsDBNull(6) ? null : reader.GetDateTime(6));
    }

    public async Task<string?> GetAvatarUrlAsync(int userId)
    {
        await using var cmd = db.CreateCommand(
            "SELECT avatar_url FROM user_profiles WHERE user_id = @userId");
        cmd.Parameters.AddWithValue("userId", userId);
        var result = await cmd.ExecuteScalarAsync();
        return result is DBNull or null ? null : (string)result;
    }

    public async Task<string> GetChosenPresenceAsync(int userId)
    {
        await using var cmd = db.CreateCommand(
            "SELECT presence FROM user_profiles WHERE user_id = @userId");
        cmd.Parameters.AddWithValue("userId", userId);
        var result = await cmd.ExecuteScalarAsync();
        return result is string p ? p : "online";
    }

    public async Task UpdateBioAndStatusAsync(int userId, string bio, string statusText)
    {
        await using var cmd = db.CreateCommand(
            """
            INSERT INTO user_profiles (user_id, bio, status_text)
            VALUES (@userId, @bio, @statusText)
            ON CONFLICT (user_id)
            DO UPDATE SET bio = EXCLUDED.bio, status_text = EXCLUDED.status_text
            """);
        cmd.Parameters.AddWithValue("userId", userId);
        cmd.Parameters.AddWithValue("bio", bio);
        cmd.Parameters.AddWithValue("statusText", statusText);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task UpdateAvatarUrlAsync(int userId, string? avatarUrl)
    {
        await using var cmd = db.CreateCommand(
            """
            INSERT INTO user_profiles (user_id, avatar_url)
            VALUES (@userId, @avatarUrl)
            ON CONFLICT (user_id)
            DO UPDATE SET avatar_url = EXCLUDED.avatar_url
            """);
        cmd.Parameters.AddWithValue("userId", userId);
        cmd.Parameters.AddWithValue("avatarUrl", (object?)avatarUrl ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<DateTime?> UpdatePresenceAsync(int userId, string presence)
    {
        var touchLastSeen = presence == "invisible";
        await using var cmd = db.CreateCommand(
            touchLastSeen
                ? """
                  INSERT INTO user_profiles (user_id, presence, last_seen_at)
                  VALUES (@userId, @presence, NOW())
                  ON CONFLICT (user_id)
                  DO UPDATE SET presence = EXCLUDED.presence, last_seen_at = NOW()
                  RETURNING last_seen_at
                  """
                : """
                  INSERT INTO user_profiles (user_id, presence)
                  VALUES (@userId, @presence)
                  ON CONFLICT (user_id)
                  DO UPDATE SET presence = EXCLUDED.presence
                  RETURNING last_seen_at
                  """);
        cmd.Parameters.AddWithValue("userId", userId);
        cmd.Parameters.AddWithValue("presence", presence);

        var result = await cmd.ExecuteScalarAsync();
        return result is DateTime dt ? dt : null;
    }

    public async Task<DateTime> TouchLastSeenAsync(int userId)
    {
        await using var cmd = db.CreateCommand(
            """
            INSERT INTO user_profiles (user_id, last_seen_at)
            VALUES (@userId, NOW())
            ON CONFLICT (user_id)
            DO UPDATE SET last_seen_at = NOW()
            RETURNING last_seen_at
            """);
        cmd.Parameters.AddWithValue("userId", userId);
        return (DateTime)(await cmd.ExecuteScalarAsync())!;
    }
}
