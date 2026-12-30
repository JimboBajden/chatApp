namespace chatAppApi.Models;

public record AuthRequest(string Username, string Password);

public record CreateRoomRequest(string Name);

public record UpdateProfileRequest(string Bio, string StatusText);

public record UpdatePresenceRequest(string Presence);

public record UserProfileDto(
    int Id,
    string Username,
    string? AvatarUrl,
    string Bio,
    string StatusText,
    string Presence,
    DateTime? LastSeenAt);

public record UserSummary(
    int Id,
    string Username,
    int UnreadCount,
    string? AvatarUrl,
    string Bio,
    string StatusText,
    string Presence,
    DateTime? LastSeenAt);

public record DirectMessageDto(
    int Id,
    int SenderId,
    string SenderUsername,
    string? SenderAvatarUrl,
    int ReceiverId,
    string Text,
    DateTime SentAt);

public record RoomSummary(int Id, string Name, bool IsMember, int UnreadCount);

public record RoomMessageDto(
    int Id,
    int RoomId,
    int SenderId,
    string SenderUsername,
    string? SenderAvatarUrl,
    string Text,
    DateTime SentAt);

public record PeerStatusDto(int LastDeliveredMessageId, int LastReadMessageId);

public record RoomReceiptDto(
    int UserId,
    string Username,
    int LastDeliveredMessageId,
    int LastReadMessageId);

public record ChatStatusUpdate(
    string ChatType,
    int TargetId,
    int UserId,
    string Username,
    int LastDeliveredMessageId,
    int LastReadMessageId);

public record RoomMemberDto(
    int Id,
    string Username,
    string? AvatarUrl,
    string Bio,
    string StatusText,
    string Presence,
    DateTime? LastSeenAt);

public record PresenceUpdateDto(
    int UserId,
    string Presence,
    DateTime? LastSeenAt);

public record DmHistoryResponse(
    IReadOnlyList<DirectMessageDto> Messages,
    PeerStatusDto PeerStatus);

public record RoomHistoryResponse(
    IReadOnlyList<RoomMessageDto> Messages,
    IReadOnlyList<RoomReceiptDto> ReadReceipts,
    IReadOnlyList<RoomMemberDto> Members);
