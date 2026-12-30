using Npgsql;

namespace chatAppApi.Data;

public static class DatabaseInitializer
{
    public static async Task InitializeAsync(NpgsqlDataSource db)
    {
        await using var cmd = db.CreateCommand(
            """
            CREATE TABLE IF NOT EXISTS users (
                id SERIAL PRIMARY KEY,
                username TEXT NOT NULL UNIQUE,
                password TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS messages (
                id SERIAL PRIMARY KEY,
                sender_id INTEGER NOT NULL REFERENCES users(id),
                receiver_id INTEGER NOT NULL REFERENCES users(id),
                message_text TEXT NOT NULL,
                sent_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP
            );

            CREATE TABLE IF NOT EXISTS rooms (
                id SERIAL PRIMARY KEY,
                name TEXT NOT NULL UNIQUE,
                created_by INTEGER NOT NULL REFERENCES users(id) ON DELETE CASCADE,
                created_at TIMESTAMP NOT NULL DEFAULT CURRENT_TIMESTAMP
            );

            CREATE TABLE IF NOT EXISTS room_members (
                room_id INTEGER NOT NULL REFERENCES rooms(id) ON DELETE CASCADE,
                user_id INTEGER NOT NULL REFERENCES users(id) ON DELETE CASCADE,
                joined_at TIMESTAMP NOT NULL DEFAULT CURRENT_TIMESTAMP,
                PRIMARY KEY (room_id, user_id)
            );

            CREATE TABLE IF NOT EXISTS room_messages (
                id SERIAL PRIMARY KEY,
                room_id INTEGER NOT NULL REFERENCES rooms(id) ON DELETE CASCADE,
                sender_id INTEGER NOT NULL REFERENCES users(id) ON DELETE CASCADE,
                message_text TEXT NOT NULL,
                sent_at TIMESTAMP NOT NULL DEFAULT CURRENT_TIMESTAMP
            );

            CREATE TABLE IF NOT EXISTS chat_reads (
                user_id INTEGER NOT NULL REFERENCES users(id) ON DELETE CASCADE,
                chat_type TEXT NOT NULL CHECK (chat_type IN ('dm', 'room')),
                target_id INTEGER NOT NULL,
                last_delivered_message_id INTEGER NOT NULL DEFAULT 0,
                last_read_message_id INTEGER NOT NULL DEFAULT 0,
                PRIMARY KEY (user_id, chat_type, target_id)
            );

            CREATE TABLE IF NOT EXISTS user_profiles (
                user_id INTEGER PRIMARY KEY REFERENCES users(id) ON DELETE CASCADE,
                avatar_url TEXT,
                bio TEXT NOT NULL DEFAULT '',
                status_text TEXT NOT NULL DEFAULT '',
                presence TEXT NOT NULL DEFAULT 'online' CHECK (presence IN ('online', 'idle', 'dnd', 'invisible')),
                last_seen_at TIMESTAMPTZ
            );

            CREATE INDEX IF NOT EXISTS idx_room_members_user_id
                ON room_members (user_id);

            CREATE INDEX IF NOT EXISTS idx_room_messages_room_sent_at
                ON room_messages (room_id, sent_at, id);

            CREATE INDEX IF NOT EXISTS idx_chat_reads_target
                ON chat_reads (chat_type, target_id);
            """);

        await cmd.ExecuteNonQueryAsync();
    }
}
