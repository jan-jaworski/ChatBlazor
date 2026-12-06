using ChatBlazor.Api.DataAccess;
using ChatBlazor.Api.Features.Presence;
using ChatBlazor.Api.Infrastructure;
using ChatBlazor.Contracts.Hub;
using Dapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace ChatBlazor.Api.Hubs;

[Authorize]
internal sealed class ChatHub(IPresenceTracker presence, IDbConnectionFactory db, Serilog.ILogger log) : Hub
{
    public override async Task OnConnectedAsync()
    {
        var userId = Context.User!.GetUserId();

        if (presence.UserConnected(userId, Context.ConnectionId))
        {
            await Clients.Others.SendAsync(ChatHubEvents.ReceiveUserStatus, userId, true);
        }

        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var userId = Context.User!.GetUserId();

        if (presence.UserDisconnected(userId, Context.ConnectionId))
        {
            await Clients.Others.SendAsync(ChatHubEvents.ReceiveUserStatus, userId, false);
        }

        await base.OnDisconnectedAsync(exception);
    }

    public async Task SendTyping(Guid chatId, bool isTyping)
    {
        var userId = Context.User!.GetUserId();
        var ct = Context.ConnectionAborted;

        try
        {
            const string sql = """
                SELECT UserId
                FROM dbo.ChatParticipants
                WHERE ChatId = @chatId
                """;

            await using var connection = await db.CreateAsync(ct);
            var command = new CommandDefinition(sql, new { chatId }, cancellationToken: ct);
            var participantIds = (await connection.QueryAsync<Guid>(command)).ToList();

            if (!participantIds.Contains(userId))
            {
                return;
            }

            var otherUserIds = participantIds
                .Where(id => id != userId)
                .Select(id => id.ToString())
                .ToList();

            var notification = new TypingNotificationDto(chatId, userId, Context.User!.GetUserName(), isTyping);
            await Clients.Users(otherUserIds).SendAsync(ChatHubEvents.ReceiveTyping, notification, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.Error(ex, "Blad przy wysylaniu powiadomienia o pisaniu w czacie {ChatId}", chatId);
        }
    }
}
