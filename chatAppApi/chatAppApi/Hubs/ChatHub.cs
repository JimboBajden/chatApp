using Microsoft.AspNetCore.SignalR;

namespace chatAppApi.Hubs;

public class ChatHub:Hub
{
    public static List<string> users = new List<string>();
    public async Task SendMessage(string user, string message)
    {
        await Clients.All.SendAsync("ReceiveMessage", user, message);
    }
    
    public async Task SendDirectMessage(string recipientConnectionId, string sender, string message)
    {
        if (string.IsNullOrWhiteSpace(recipientConnectionId))
        {
            return;
        }

        await Clients.Client(recipientConnectionId).SendAsync("ReceiveMessage", sender, message);
        await Clients.Caller.SendAsync("ReceiveMessage", sender, message);
    }

    public async override Task OnConnectedAsync()
    {
        users.Add(Context.ConnectionId);
        await Clients.All.SendAsync("UserConnected", users);

    }

    public async override Task OnDisconnectedAsync(Exception? exception)
    {
        users.Remove(Context.ConnectionId);
        await Clients.All.SendAsync("UserConnected", users);
    }
}