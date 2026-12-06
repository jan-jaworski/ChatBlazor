using ChatBlazor.Contracts.Users;

namespace ChatBlazor.Contracts.Chats;

public sealed record CreateDirectChatRequest(Guid OtherUserId);

public sealed record CreateGroupChatRequest(string Name, IReadOnlyList<Guid> ParticipantIds);

public sealed record ChatSummaryDto(
    Guid Id,
    bool IsGroup,
    string DisplayName,
    Guid? OtherUserId,
    bool IsOnline,
    string? LastMessageContent,
    DateTime? LastMessageAt,
    IReadOnlyList<UserDto> Participants);
