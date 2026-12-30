using System.Security.Claims;
using chatAppApi.Data;
using chatAppApi.Models;

namespace chatAppApi.Endpoints;

public static class ChatEndpoints
{
    public static void MapChatEndpoints(this WebApplication app)
    {
        app.MapGet("/users", async (ClaimsPrincipal user, UserRepository users) =>
        {
            var list = await users.GetOtherUsersWithUnreadAsync(user.GetUserId());
            return Results.Ok(list);
        }).RequireAuthorization();

        app.MapGet("/messages/{otherUserId:int}", async (
            int otherUserId,
            ClaimsPrincipal user,
            MessageRepository messages,
            ReadReceiptRepository receipts) =>
        {
            var myId = user.GetUserId();
            var history = await messages.GetDirectMessagesAsync(myId, otherUserId);
            var peerStatus = await receipts.GetDmPeerStatusAsync(otherUserId, myId);
            return Results.Ok(new DmHistoryResponse(history, peerStatus));
        }).RequireAuthorization();
    }
}
