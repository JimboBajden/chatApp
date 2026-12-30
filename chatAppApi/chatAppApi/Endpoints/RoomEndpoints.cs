using System.Security.Claims;
using Microsoft.AspNetCore.SignalR;
using chatAppApi.Data;
using chatAppApi.Hubs;
using chatAppApi.Models;

namespace chatAppApi.Endpoints;

public static class RoomEndpoints
{
    public static void MapRoomEndpoints(this WebApplication app)
    {
        app.MapGet("/rooms", async (ClaimsPrincipal user, RoomRepository rooms) =>
        {
            var list = await rooms.GetRoomsForUserAsync(user.GetUserId());
            return Results.Ok(list);
        }).RequireAuthorization();

        app.MapPost("/rooms", async (
            CreateRoomRequest request,
            ClaimsPrincipal user,
            RoomRepository rooms,
            IHubContext<ChatHub> hubContext) =>
        {
            var name = request.Name.Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                return Results.BadRequest("Room name is required.");
            }

            var created = await rooms.CreateRoomAsync(name, user.GetUserId());
            if (created is null)
            {
                return Results.Conflict("A room with that name already exists.");
            }

            await hubContext.Clients.All.SendAsync("RoomsChanged");
            return Results.Ok(created);
        }).RequireAuthorization();

        app.MapGet("/rooms/{roomId:int}/messages", async (
            int roomId,
            ClaimsPrincipal user,
            RoomRepository rooms,
            ReadReceiptRepository receipts) =>
        {
            if (!await rooms.IsMemberAsync(roomId, user.GetUserId()))
            {
                return Results.Forbid();
            }

            var history = await rooms.GetRoomMessagesAsync(roomId);
            var roomReceipts = await receipts.GetRoomReceiptsAsync(roomId);
            var members = await rooms.GetRoomMembersAsync(roomId);
            return Results.Ok(new RoomHistoryResponse(history, roomReceipts, members));
        }).RequireAuthorization();
    }
}
