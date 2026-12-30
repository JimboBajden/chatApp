using System.Collections.Concurrent;

namespace chatAppApi.Services;

public class PresenceTracker
{
    private readonly ConcurrentDictionary<int, int> _connections = new();
    private readonly ConcurrentDictionary<int, string> _chosenPresence = new();

    public void UserConnected(int userId, string chosenPresence)
    {
        _connections.AddOrUpdate(userId, 1, (_, count) => count + 1);
        _chosenPresence[userId] = chosenPresence;
    }

    public bool UserDisconnected(int userId)
    {
        var remaining = _connections.AddOrUpdate(userId, 0, (_, count) => count - 1);
        if (remaining <= 0)
        {
            _connections.TryRemove(userId, out _);
            return true; // last tab/connection closed
        }
        return false;
    }

    public void SetChosenPresence(int userId, string presence)
    {
        _chosenPresence[userId] = presence;
    }

    public bool IsConnected(int userId) =>
        _connections.TryGetValue(userId, out var count) && count > 0;

    public string GetVisibleStatus(int userId, string? dbPresence = null)
    {
        if (!IsConnected(userId)) return "offline";

        var chosen = dbPresence
            ?? (_chosenPresence.TryGetValue(userId, out var p) ? p : "online");

        return chosen == "invisible" ? "offline" : chosen;
    }

    public int[] GetVisibleOnlineUserIds() =>
        _connections.Keys
            .Where(id => GetVisibleStatus(id) != "offline")
            .ToArray();
}
