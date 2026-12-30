namespace chatAppApi.Models;

public record AuthRequest(string Username, string Password);

public record CreateRoomRequest(string Name);

public record UserSummary(int Id, string Username, int UnreadCount);

public record DirectMessageDto(
    int Id,
    int SenderId,
    string SenderUsername,
    int ReceiverId,
    string Text,
    DateTime SentAt);

public record RoomSummary(int Id, string Name, bool IsMember, int UnreadCount);

public record RoomMessageDto(
    int Id,
    int RoomId,
    int SenderId,
    string SenderUsername,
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

public record RoomMemberDto(int Id, string Username);

public record DmHistoryResponse(
    IReadOnlyList<DirectMessageDto> Messages,
    PeerStatusDto PeerStatus);

public record RoomHistoryResponse(
    IReadOnlyList<RoomMessageDto> Messages,
    IReadOnlyList<RoomReceiptDto> ReadReceipts,
    IReadOnlyList<RoomMemberDto> Members);
