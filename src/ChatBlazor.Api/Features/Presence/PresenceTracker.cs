using System.Collections.Concurrent;

namespace ChatBlazor.Api.Features.Presence;

internal sealed class PresenceTracker : IPresenceTracker
{
    private readonly ConcurrentDictionary<Guid, HashSet<string>> _connections = new();

    public bool UserConnected(Guid userId, string connectionId)
    {
        while (true)
        {
            var set = _connections.GetOrAdd(userId, _ => []);

            lock (set)
            {
                // Zbior mogl zostac usuniety ze slownika przez rownolegle rozlaczenie - wtedy ponawiamy
                if (!_connections.TryGetValue(userId, out var current) || !ReferenceEquals(current, set))
                {
                    continue;
                }

                set.Add(connectionId);
                return set.Count == 1;
            }
        }
    }

    public bool UserDisconnected(Guid userId, string connectionId)
    {
        if (!_connections.TryGetValue(userId, out var set))
        {
            return false;
        }

        lock (set)
        {
            if (!set.Remove(connectionId))
            {
                return false;
            }

            if (set.Count > 0)
            {
                return false;
            }

            _connections.TryRemove(new KeyValuePair<Guid, HashSet<string>>(userId, set));
            return true;
        }
    }

    public bool IsOnline(Guid userId)
        => _connections.ContainsKey(userId);

    public IReadOnlySet<Guid> GetOnlineUsers(IEnumerable<Guid> userIds)
        => userIds.Where(IsOnline).ToHashSet();
}
