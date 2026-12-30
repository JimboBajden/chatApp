using System.Security.Claims;
using Microsoft.AspNetCore.SignalR;
using chatAppApi.Data;
using chatAppApi.Hubs;
using chatAppApi.Models;
using chatAppApi.Services;

namespace chatAppApi.Endpoints;

public static class ProfileEndpoints
{
    private const long MaxAvatarBytes = 2 * 1024 * 1024; // 2 MB
    private static readonly HashSet<string> AllowedExtensions =
        new(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".webp", ".gif" };

    public static void MapProfileEndpoints(this WebApplication app)
    {
        app.MapGet("/profile/me", async (ClaimsPrincipal user, ProfileRepository profiles) =>
        {
            var profile = await profiles.GetProfileAsync(user.GetUserId());
            return profile is null ? Results.NotFound() : Results.Ok(profile);
        }).RequireAuthorization();

        app.MapPut("/profile", async (
            UpdateProfileRequest request,
            ClaimsPrincipal user,
            ProfileRepository profiles,
            PresenceTracker presence,
            IHubContext<ChatHub> hubContext) =>
        {
            var myId = user.GetUserId();
            var bio = (request.Bio ?? "").Trim();
            var statusText = (request.StatusText ?? "").Trim();
            if (bio.Length > 200) bio = bio[..200];
            if (statusText.Length > 60) statusText = statusText[..60];

            await profiles.UpdateBioAndStatusAsync(myId, bio, statusText);
            var updated = await profiles.GetProfileAsync(myId);
            if (updated is null) return Results.NotFound();

            await BroadcastPublicProfileAsync(hubContext, presence, updated);
            return Results.Ok(updated);
        }).RequireAuthorization();

        app.MapPut("/profile/presence", async (
            UpdatePresenceRequest request,
            ClaimsPrincipal user,
            ProfileRepository profiles,
            PresenceTracker presence,
            IHubContext<ChatHub> hubContext) =>
        {
            var chosen = (request.Presence ?? "").Trim().ToLowerInvariant();
            if (!ProfileRepository.ValidPresences.Contains(chosen))
            {
                return Results.BadRequest("Presence must be online, idle, dnd, or invisible.");
            }

            var myId = user.GetUserId();
            var lastSeenAt = await profiles.UpdatePresenceAsync(myId, chosen);
            presence.SetChosenPresence(myId, chosen);

            var visible = presence.GetVisibleStatus(myId, chosen);
            await hubContext.Clients.All.SendAsync("OnlineUsersChanged", presence.GetVisibleOnlineUserIds());
            await hubContext.Clients.All.SendAsync("PresenceChanged",
                new PresenceUpdateDto(myId, visible, lastSeenAt));

            return Results.Ok(new { presence = chosen, visiblePresence = visible, lastSeenAt });
        }).RequireAuthorization();

        app.MapPost("/profile/avatar", async (
            IFormFile file,
            ClaimsPrincipal user,
            ProfileRepository profiles,
            PresenceTracker presence,
            IWebHostEnvironment env,
            IHubContext<ChatHub> hubContext) =>
        {
            if (file.Length == 0) return Results.BadRequest("No file uploaded.");
            if (file.Length > MaxAvatarBytes) return Results.BadRequest("Avatar must be 2 MB or smaller.");

            var ext = Path.GetExtension(file.FileName);
            if (string.IsNullOrEmpty(ext) || !AllowedExtensions.Contains(ext))
            {
                return Results.BadRequest("Allowed formats: PNG, JPG, WEBP, GIF.");
            }

            var myId = user.GetUserId();
            var uploadsDir = Path.Combine(env.ContentRootPath, "wwwroot", "uploads", "avatars");
            Directory.CreateDirectory(uploadsDir);

            // Clean up any previous avatar files for this user
            foreach (var oldFile in Directory.GetFiles(uploadsDir, $"avatar_{myId}.*"))
            {
                File.Delete(oldFile);
            }

            var fileName = $"avatar_{myId}{ext.ToLowerInvariant()}";
            var fullPath = Path.Combine(uploadsDir, fileName);
            await using (var stream = File.Create(fullPath))
            {
                await file.CopyToAsync(stream);
            }

            var avatarUrl = $"/uploads/avatars/{fileName}?v={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
            await profiles.UpdateAvatarUrlAsync(myId, avatarUrl);

            var updated = await profiles.GetProfileAsync(myId);
            if (updated is not null)
            {
                await BroadcastPublicProfileAsync(hubContext, presence, updated);
            }

            return Results.Ok(new { avatarUrl });
        })
        .RequireAuthorization()
        .DisableAntiforgery();
    }

    private static Task BroadcastPublicProfileAsync(
        IHubContext<ChatHub> hubContext,
        PresenceTracker presence,
        UserProfileDto profile)
    {
        var publicProfile = profile with
        {
            Presence = presence.GetVisibleStatus(profile.Id, profile.Presence)
        };
        return hubContext.Clients.All.SendAsync("ProfileUpdated", publicProfile);
    }
}
