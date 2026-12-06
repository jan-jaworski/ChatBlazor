using ChatBlazor.Api.Features.Presence;

namespace ChatBlazor.UnitTests;

public sealed class PresenceTrackerTests
{
    [Fact]
    public void UserConnected_TwoTabsSameUser_ReturnsTrueOnlyOnFirst()
    {
        var tracker = new PresenceTracker();
        var userId = Guid.NewGuid();

        var firstConnected = tracker.UserConnected(userId, "conn-1");
        var secondConnected = tracker.UserConnected(userId, "conn-2");

        Assert.True(firstConnected);
        Assert.False(secondConnected);
        Assert.True(tracker.IsOnline(userId));
    }

    [Fact]
    public void UserDisconnected_OneOfTwoTabs_ReturnsFalseAndUserRemainsOnline()
    {
        var tracker = new PresenceTracker();
        var userId = Guid.NewGuid();
        tracker.UserConnected(userId, "conn-1");
        tracker.UserConnected(userId, "conn-2");

        var becameOffline = tracker.UserDisconnected(userId, "conn-1");

        Assert.False(becameOffline);
        Assert.True(tracker.IsOnline(userId));
    }

    [Fact]
    public void UserDisconnected_LastTab_ReturnsTrueAndUserBecomesOffline()
    {
        var tracker = new PresenceTracker();
        var userId = Guid.NewGuid();
        tracker.UserConnected(userId, "conn-1");
        tracker.UserConnected(userId, "conn-2");
        tracker.UserDisconnected(userId, "conn-1");

        var becameOffline = tracker.UserDisconnected(userId, "conn-2");

        Assert.True(becameOffline);
        Assert.False(tracker.IsOnline(userId));
    }

    [Fact]
    public void UserDisconnected_UnknownUserOrConnection_ReturnsFalse()
    {
        var tracker = new PresenceTracker();
        var userId = Guid.NewGuid();
        tracker.UserConnected(userId, "conn-1");

        Assert.False(tracker.UserDisconnected(Guid.NewGuid(), "conn-1"));
        Assert.False(tracker.UserDisconnected(userId, "conn-unknown"));
        Assert.True(tracker.IsOnline(userId));
    }

    [Fact]
    public void GetOnlineUsers_ReturnsOnlyConnectedUsers()
    {
        var tracker = new PresenceTracker();
        var onlineA = Guid.NewGuid();
        var onlineB = Guid.NewGuid();
        var offline = Guid.NewGuid();

        tracker.UserConnected(onlineA, "conn-a");
        tracker.UserConnected(onlineB, "conn-b");

        var result = tracker.GetOnlineUsers([onlineA, onlineB, offline]);

        Assert.Equal(2, result.Count);
        Assert.Contains(onlineA, result);
        Assert.Contains(onlineB, result);
        Assert.DoesNotContain(offline, result);
    }

    [Fact]
    public async Task ConcurrentConnectAndDisconnect_MaintainsConsistentState()
    {
        var tracker = new PresenceTracker();
        var userIds = Enumerable.Range(0, 10).Select(_ => Guid.NewGuid()).ToArray();
        var operations = (
            from userId in userIds
            from tab in Enumerable.Range(0, 20)
            select (UserId: userId, ConnectionId: $"conn-{tab}")
        ).ToArray();

        await Parallel.ForEachAsync(operations, (op, _) =>
        {
            tracker.UserConnected(op.UserId, op.ConnectionId);
            return ValueTask.CompletedTask;
        });

        Assert.Equal(userIds.Length, tracker.GetOnlineUsers(userIds).Count);

        await Parallel.ForEachAsync(operations, (op, _) =>
        {
            tracker.UserDisconnected(op.UserId, op.ConnectionId);
            return ValueTask.CompletedTask;
        });

        Assert.Empty(tracker.GetOnlineUsers(userIds));
        Assert.All(userIds, id => Assert.False(tracker.IsOnline(id)));
    }
}
