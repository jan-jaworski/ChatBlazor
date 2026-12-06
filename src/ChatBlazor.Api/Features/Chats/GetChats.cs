using System.Security.Claims;
using ChatBlazor.Api.DataAccess;
using ChatBlazor.Api.Features.Presence;
using ChatBlazor.Api.Infrastructure;
using ChatBlazor.Contracts.Chats;
using ChatBlazor.Contracts.Users;
using Dapper;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ChatBlazor.Api.Features.Chats;

internal static class GetChats
{
    private const string sql =
        """
        SELECT c.Id         AS Id,
               c.IsGroup    AS IsGroup,
               c.Name       AS Name,
               c.CreatedAt  AS CreatedAt,
               lm.Content   AS LastMessageContent,
               lm.CreatedAt AS LastMessageAt
        FROM dbo.ChatParticipants cp
            JOIN dbo.Chats c ON c.Id = cp.ChatId
            OUTER APPLY (
                SELECT TOP 1 m.Content, m.CreatedAt
                FROM dbo.Messages m
                WHERE m.ChatId = c.Id
                ORDER BY m.Id DESC
            ) lm
        WHERE cp.UserId = @CurrentUserId
        ORDER BY COALESCE(lm.CreatedAt, c.CreatedAt) DESC
        """;

    private const string participantsSql =
        """
        SELECT cp.ChatId AS ChatId,
               u.Id      AS UserId,
               u.UserName AS UserName
        FROM dbo.ChatParticipants cp
            JOIN dbo.Users u ON u.Id = cp.UserId
        WHERE cp.ChatId IN @ChatIds
        ORDER BY u.UserName
        """;

    public static IEndpointRouteBuilder MapGetChats(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/chats", Handle)
            .WithName(nameof(GetChats))
            .RequireAuthorization();

        return app;
    }

    private static async Task<Results<Ok<List<ChatSummaryDto>>, InternalServerError>> Handle(
        ClaimsPrincipal user,
        IDbConnectionFactory db,
        IPresenceTracker presence,
        Serilog.ILogger log,
        CancellationToken ct)
    {
        var currentUserId = user.GetUserId();

        try
        {
            await using var connection = await db.CreateAsync(ct);

            var chatsCommand = new CommandDefinition(sql, new { CurrentUserId = currentUserId }, cancellationToken: ct);
            var chats = (await connection.QueryAsync<ChatRow>(chatsCommand)).ToList();

            if (chats.Count == 0)
            {
                return TypedResults.Ok(new List<ChatSummaryDto>());
            }

            var chatIds = chats.Select(c => c.Id).ToArray();
            var participantsCommand = new CommandDefinition(participantsSql, new { ChatIds = chatIds }, cancellationToken: ct);
            var participantRows = (await connection.QueryAsync<ParticipantRow>(participantsCommand)).ToList();

            var participantsByChat = participantRows.ToLookup(p => p.ChatId);
            var onlineUsers = presence.GetOnlineUsers(participantRows.Select(p => p.UserId).Distinct());

            var result = new List<ChatSummaryDto>(chats.Count);
            foreach (var chat in chats)
            {
                var chatParticipants = participantsByChat[chat.Id].ToList();
                var participantDtos = chatParticipants
                    .Select(p => new UserDto(p.UserId, p.UserName, onlineUsers.Contains(p.UserId)))
                    .ToList();

                string displayName;
                Guid? otherUserId;
                bool isOnline;

                if (chat.IsGroup)
                {
                    displayName = chat.Name ?? string.Empty;
                    otherUserId = null;
                    isOnline = chatParticipants.Any(p => p.UserId != currentUserId && onlineUsers.Contains(p.UserId));
                }
                else
                {
                    var other = chatParticipants.FirstOrDefault(p => p.UserId != currentUserId);
                    displayName = other?.UserName ?? string.Empty;
                    otherUserId = other?.UserId;
                    isOnline = other is not null && onlineUsers.Contains(other.UserId);
                }

                result.Add(new ChatSummaryDto(
                    chat.Id,
                    chat.IsGroup,
                    displayName,
                    otherUserId,
                    isOnline,
                    chat.LastMessageContent,
                    chat.LastMessageAt,
                    participantDtos));
            }

            return TypedResults.Ok(result);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.Error(ex, "Blad pobierania listy czatow dla uzytkownika : {userId}", currentUserId);
            return TypedResults.InternalServerError();
        }
    }

    private sealed record ChatRow(
        Guid Id,
        bool IsGroup,
        string? Name,
        DateTime CreatedAt,
        string? LastMessageContent,
        DateTime? LastMessageAt);

    private sealed record ParticipantRow(Guid ChatId, Guid UserId, string UserName);
}
