using System.Security.Claims;
using ChatBlazor.Api.DataAccess;
using ChatBlazor.Api.Infrastructure;
using ChatBlazor.Contracts.Messages;
using Dapper;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace ChatBlazor.Api.Features.Messages;

internal static class GetChatMessages
{
    private const string membershipSql =
        """
        SELECT CAST(1 AS BIT)
        FROM dbo.ChatParticipants cp
        WHERE cp.ChatId = @ChatId
          AND cp.UserId = @UserId
        """;

    private const string sql =
        """
        SELECT TOP (@TakePlusOne)
               m.Id        AS Id,
               m.ChatId    AS ChatId,
               m.SenderId  AS SenderId,
               u.UserName  AS SenderName,
               m.Content   AS Content,
               m.CreatedAt AS CreatedAt
        FROM dbo.Messages m
            JOIN dbo.Users u ON u.Id = m.SenderId
        WHERE m.ChatId = @ChatId
          AND (@BeforeId IS NULL OR m.Id < @BeforeId)
        ORDER BY m.Id DESC
        """;

    public static IEndpointRouteBuilder MapGetChatMessages(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/chats/{chatId:guid}/messages", Handle)
            .WithName(nameof(GetChatMessages))
            .RequireAuthorization();

        return app;
    }

    private static async Task<Results<Ok<ChatMessagesPageDto>, BadRequest<string>, ForbidHttpResult, InternalServerError>> Handle(
        Guid chatId,
        [FromQuery] long? beforeId,
        [FromQuery] int? take,
        ClaimsPrincipal user,
        IDbConnectionFactory db,
        Serilog.ILogger log,
        CancellationToken ct)
    {
        var effectiveTake = take ?? 30;

        if (effectiveTake < 1 || effectiveTake > 100)
        {
            return TypedResults.BadRequest("Parametr take musi mieścić się w przedziale od 1 do 100.");
        }

        var currentUserId = user.GetUserId();

        try
        {
            await using var connection = await db.CreateAsync(ct);

            var membershipCommand = new CommandDefinition(
                membershipSql,
                new { ChatId = chatId, UserId = currentUserId },
                cancellationToken: ct);
            var isMember = await connection.ExecuteScalarAsync<bool>(membershipCommand);

            if (!isMember)
            {
                return TypedResults.Forbid();
            }

            var messagesCommand = new CommandDefinition(
                sql,
                new { ChatId = chatId, BeforeId = beforeId, TakePlusOne = effectiveTake + 1 },
                cancellationToken: ct);
            var messages = (await connection.QueryAsync<MessageDto>(messagesCommand)).ToList();

            var hasMore = messages.Count > effectiveTake;
            if (hasMore)
            {
                messages.RemoveAt(messages.Count - 1);
            }

            messages.Reverse();

            long? nextBeforeId = hasMore && messages.Count > 0
                ? messages[0].Id
                : null;

            return TypedResults.Ok(new ChatMessagesPageDto(messages, hasMore, nextBeforeId));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.Error(ex, "Blad pobierania wiadomosci dla czatu : {chatId}", chatId);
            return TypedResults.InternalServerError();
        }
    }
}
