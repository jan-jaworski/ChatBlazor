namespace ChatBlazor.Api.Features.Presence;

// Implementacja (PresenceTracker, Singleton) w Etapie 1 — strumien SignalR + Presence
internal interface IPresenceTracker
{
    // true tylko przy pierwszym polaczeniu uzytkownika (wtedy hub rozglasza status online)
    bool UserConnected(Guid userId, string connectionId);

    // true tylko przy zamknieciu ostatniego polaczenia uzytkownika (wtedy hub rozglasza status offline)
    bool UserDisconnected(Guid userId, string connectionId);

    bool IsOnline(Guid userId);

    // Zwraca podzbior przekazanych identyfikatorow, ktore sa aktualnie online
    IReadOnlySet<Guid> GetOnlineUsers(IEnumerable<Guid> userIds);
}
