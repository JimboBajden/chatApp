using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using chatAppApi.Data;
using chatAppApi.Models;
using chatAppApi.Services;

namespace chatAppApi.Hubs;

[Authorize]
public class ChatHub(
    MessageRepository messages,
    RoomRepository rooms,
    ReadReceiptRepository receipts,
    ProfileRepository profiles,
    PresenceTracker presence) : Hub
{
    private int CurrentUserId => int.Parse(Context.UserIdentifier!);
    private string CurrentUsername => Context.User!.Identity!.Name!;

    public async Task SendDirectMessage(int recipientId, string message)
    {
        if (string.IsNullOrWhiteSpace(message)) return;

        var avatarUrl = await profiles.GetAvatarUrlAsync(CurrentUserId);
        var saved = await messages.InsertDirectMessageAsync(
            CurrentUserId, CurrentUsername, avatarUrl, recipientId, message.Trim());

        await receipts.UpsertCursorAsync(CurrentUserId, "dm", recipientId, saved.Id, saved.Id);

        await Clients.User(recipientId.ToString()).SendAsync("ReceiveDirectMessage", saved);
        if (recipientId != CurrentUserId)
        {
            await Clients.User(CurrentUserId.ToString()).SendAsync("ReceiveDirectMessage", saved);
        }
    }

    public async Task JoinRoom(int roomId)
    {
        if (!await rooms.RoomExistsAsync(roomId)) return;

        await rooms.AddMemberAsync(roomId, CurrentUserId);
        await Groups.AddToGroupAsync(Context.ConnectionId, RoomGroup(roomId));

        var members = await rooms.GetRoomMembersAsync(roomId);
        await Clients.Group(RoomGroup(roomId)).SendAsync("RoomMembersChanged", roomId, members);
    }

    public async Task SendRoomMessage(int roomId, string message)
    {
        if (string.IsNullOrWhiteSpace(message)) return;
        if (!await rooms.IsMemberAsync(roomId, CurrentUserId)) return;

        var avatarUrl = await profiles.GetAvatarUrlAsync(CurrentUserId);
        var saved = await rooms.InsertRoomMessageAsync(
            roomId, CurrentUserId, CurrentUsername, avatarUrl, message.Trim());

        await receipts.UpsertCursorAsync(CurrentUserId, "room", roomId, saved.Id, saved.Id);
        await Clients.Group(RoomGroup(roomId)).SendAsync("ReceiveRoomMessage", saved);
    }

    public async Task MarkDelivered(string chatType, int targetId, int messageId)
    {
        if ((chatType != "dm" && chatType != "room") || messageId <= 0) return;
        if (chatType == "room" && !await rooms.IsMemberAsync(targetId, CurrentUserId)) return;

        var cursor = await receipts.UpsertCursorAsync(CurrentUserId, chatType, targetId, messageId, 0);
        await BroadcastStatusAsync(CreateStatus(chatType, targetId, cursor), includeSelf: false);
    }

    public async Task MarkRead(string chatType, int targetId, int messageId)
    {
        if ((chatType != "dm" && chatType != "room") || messageId <= 0) return;
        if (chatType == "room" && !await rooms.IsMemberAsync(targetId, CurrentUserId)) return;

        var cursor = await receipts.UpsertCursorAsync(CurrentUserId, chatType, targetId, messageId, messageId);
        await BroadcastStatusAsync(CreateStatus(chatType, targetId, cursor), includeSelf: true);
    }

    public override async Task OnConnectedAsync()
    {
        var chosenPresence = await profiles.GetChosenPresenceAsync(CurrentUserId);
        presence.UserConnected(CurrentUserId, chosenPresence);

        foreach (var roomId in await rooms.GetMemberRoomIdsAsync(CurrentUserId))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, RoomGroup(roomId));
        }

        foreach (var (senderId, maxId) in await receipts.GetUndeliveredDmsAsync(CurrentUserId))
        {
            var cursor = await receipts.UpsertCursorAsync(CurrentUserId, "dm", senderId, maxId, 0);
            await BroadcastStatusAsync(CreateStatus("dm", senderId, cursor), includeSelf: false);
        }

        foreach (var (roomId, maxId) in await receipts.GetUndeliveredRoomsAsync(CurrentUserId))
        {
            var cursor = await receipts.UpsertCursorAsync(CurrentUserId, "room", roomId, maxId, 0);
            await BroadcastStatusAsync(CreateStatus("room", roomId, cursor), includeSelf: false);
        }

        var visibleStatus = presence.GetVisibleStatus(CurrentUserId, chosenPresence);
        await Clients.All.SendAsync("OnlineUsersChanged", presence.GetVisibleOnlineUserIds());
        await Clients.All.SendAsync("PresenceChanged",
            new PresenceUpdateDto(CurrentUserId, visibleStatus, null));

        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var wentOffline = presence.UserDisconnected(CurrentUserId);
        if (wentOffline)
        {
            var lastSeenAt = await profiles.TouchLastSeenAsync(CurrentUserId);
            await Clients.All.SendAsync("PresenceChanged",
                new PresenceUpdateDto(CurrentUserId, "offline", lastSeenAt));
        }

        await Clients.All.SendAsync("OnlineUsersChanged", presence.GetVisibleOnlineUserIds());
        await base.OnDisconnectedAsync(exception);
    }

    private static string RoomGroup(int roomId) => $"room:{roomId}";

    private ChatStatusUpdate CreateStatus(string chatType, int targetId, PeerStatusDto cursor) =>
        new(chatType, targetId, CurrentUserId, CurrentUsername,
            cursor.LastDeliveredMessageId, cursor.LastReadMessageId);

    private async Task BroadcastStatusAsync(ChatStatusUpdate status, bool includeSelf)
    {
        if (status.ChatType == "dm")
        {
            await Clients.User(status.TargetId.ToString()).SendAsync("ChatStatusUpdated", status);
            if (includeSelf && status.TargetId != status.UserId)
            {
                await Clients.User(status.UserId.ToString()).SendAsync("ChatStatusUpdated", status);
            }
        }
        else
        {
            await Clients.Group(RoomGroup(status.TargetId)).SendAsync("ChatStatusUpdated", status);
        }
    }
}
