# ChatApp

Real-time chat app with cookie authentication, persisted direct messages, and chat rooms.

- **Backend (`chatAppApi/`):** ASP.NET Core (.NET 10), SignalR, raw SQL with `Npgsql`, PostgreSQL
- **Frontend (`chatApp/`):** React + Vite + `@microsoft/signalr`

---

## Prerequisites

- **PostgreSQL** running locally on port `5432`
- **.NET 10 SDK** (`dotnet --version`)
- **Node.js & npm** (`node -v`)

---

## Running the App

Make sure PostgreSQL is running (`sudo systemctl start postgresql`), then open **two terminals** in the repo root:

### 1. Start the C# Backend (`http://localhost:5090`)
```bash
dotnet run --project chatAppApi/chatAppApi
```
*(Use `dotnet watch run --project chatAppApi/chatAppApi` if you want auto-reload while editing C# files.)*

### 2. Start the React Frontend (`http://localhost:5173`)
```bash
cd chatApp
npm install   # first time only
npm run dev
```

Open **http://localhost:5173** in your browser, register an account, and log in.

> **Testing with 2 users:** Open the second user in an **Incognito / Private window** (or a different browser). Regular tabs in the same browser share cookies, so logging into a second account in a normal tab overwrites the first tab's session.

---

## Database & Config Setup (Fresh Machine / Reset)

Store the Postgres connection string outside Git using `dotnet user-secrets` (local dev) or the `ConnectionStrings__ChatAppPostgres` environment variable (production):

```bash
dotnet user-secrets set "ConnectionStrings:ChatAppPostgres" \
  "Host=localhost;Database=chatappdb;Username=app;Password=YOUR_PASSWORD" \
  --project chatAppApi/chatAppApi
```

For the React frontend, copy the example env file (gitignored):

```bash
cp chatApp/.env.example chatApp/.env
```

If setting up Postgres from scratch, create the user/database and run the schema below:

```sql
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
```

---

## Endpoints & Hub Overview

- **Health:** `GET /health`
- **Auth:** `POST /register`, `POST /login`, `POST /logout`, `GET /me`
- **Profiles:** `GET /profile/me`, `PUT /profile`, `PUT /profile/presence`, `POST /profile/avatar`
- **DMs:** `GET /users`, `GET /messages/{otherUserId}`
- **Rooms:** `GET /rooms`, `POST /rooms`, `GET /rooms/{roomId}/messages`
- **SignalR Hub (`/chatHub`):** `SendDirectMessage`, `JoinRoom`, `SendRoomMessage`, `MarkDelivered`, `MarkRead`

---

## Deploying to Azure

The same codebase runs locally (`localhost`) and on Azure (single-origin ASP.NET Core serving both the API/SignalR and the built React frontend):

1. **Create an Azure Database for PostgreSQL Flexible Server** (tables & indexes are created automatically on startup by `DatabaseInitializer`).
2. **Create an Azure App Service (Linux, .NET 10 or Docker container using `Dockerfile`):**
   - Set **Configuration → General settings → WebSockets: On** (and **ARR Affinity: On**).
   - Add environment variable:
     - `ConnectionStrings__ChatAppPostgres` = `Host=<server>.postgres.database.azure.com;Database=chatappdb;Username=<user>;Password=<password>;SSL Mode=Require;Trust Server Certificate=true`
   - *(Optional, only if hosting React separately on Azure Static Web Apps):* set `Cors__AllowedOrigin` on the API and `VITE_API_URL` when building React.
   - Uploaded avatars and ASP.NET Core cookie encryption keys are automatically persisted under `/home/data/chatapp/` on Azure App Service Linux.
3. **If deploying code directly (without Docker):**
   ```bash
   # Build React into ASP.NET Core's wwwroot/
   npm --prefix chatApp ci
   npm --prefix chatApp run build
   rm -rf chatAppApi/chatAppApi/wwwroot
   cp -r chatApp/dist chatAppApi/chatAppApi/wwwroot

   # Publish backend + bundled frontend
   dotnet publish chatAppApi/chatAppApi -c Release -o ./publish
   ```
4. Verify deployment at `https://<your-app>.azurewebsites.net/health`.
