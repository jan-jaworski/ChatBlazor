namespace ChatBlazor.Contracts.Hub;

// Nazwy metod SignalR wspoldzielone przez serwer i klientow, zeby uniknac literowek w stringach
public static class ChatHubEvents
{
    // Serwer -> Klient
    public const string ReceiveMessage = "ReceiveMessage";             // MessageDto
    public const string ReceiveUserStatus = "ReceiveUserStatus";       // (Guid userId, bool isOnline)
    public const string ReceiveTyping = "ReceiveTyping";               // TypingNotificationDto
    public const string ReceiveChatCreated = "ReceiveChatCreated";     // ChatSummaryDto

    // Klient -> Serwer
    public const string SendTyping = "SendTyping";                     // (Guid chatId, bool isTyping)
}

public sealed record TypingNotificationDto(Guid ChatId, Guid UserId, string UserName, bool IsTyping);
