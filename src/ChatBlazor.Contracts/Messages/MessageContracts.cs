namespace ChatBlazor.Contracts.Messages;

public sealed record SendMessageRequest(string Content);

public sealed record MessageDto(long Id, Guid ChatId, Guid SenderId, string SenderName, string Content, DateTime CreatedAt);

public sealed record ChatMessagesPageDto(IReadOnlyList<MessageDto> Messages, bool HasMore, long? NextBeforeId);
