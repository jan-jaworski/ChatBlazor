using System.Security.Claims;
using ChatBlazor.Api.DataAccess;
using ChatBlazor.Api.Hubs;
using ChatBlazor.Api.Infrastructure;
using ChatBlazor.Contracts.Hub;
using ChatBlazor.Contracts.Messages;
using Dapper;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.SignalR;

namespace ChatBlazor.Api.Features.Messages;

internal static class SendMessage
{
    private const string participantsSql =
        """
        SELECT cp.UserId
        FROM dbo.ChatParticipants cp
        WHERE cp.ChatId = @ChatId
        """;

    private const string sql =
        """
        INSERT INTO dbo.Messages (ChatId, SenderId, Content)
        OUTPUT INSERTED.Id        AS Id,
               INSERTED.CreatedAt AS CreatedAt
        VALUES (@ChatId, @SenderId, @Content)
        """;

    public static IEndpointRouteBuilder MapSendMessage(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/chats/{chatId:guid}/messages", Handle)
            .WithName(nameof(SendMessage))
            .RequireAuthorization();

        return app;
    }

    private static async Task<Results<Created<MessageDto>, BadRequest<string>, ForbidHttpResult, InternalServerError>> Handle(
        Guid chatId,
        SendMessageRequest request,
        ClaimsPrincipal user,
        IDbConnectionFactory db,
        IHubContext<ChatHub> hubContext,
        Serilog.ILogger log,
        CancellationToken ct)
    {
        var trimmedContent = request.Content?.Trim() ?? string.Empty;

        if (string.IsNullOrEmpty(trimmedContent))
        {
            return TypedResults.BadRequest("Treść wiadomości nie może być pusta.");
        }

        if (trimmedContent.Length > 4000)
        {
            return TypedResults.BadRequest("Treść wiadomości może mieć maksymalnie 4000 znaków.");
        }

        var currentUserId = user.GetUserId();
        var senderName = user.GetUserName();

        try
        {
            await using var connection = await db.CreateAsync(ct);

            var participantsCommand = new CommandDefinition(
                participantsSql,
                new { ChatId = chatId },
                cancellationToken: ct);
            var participantIds = (await connection.QueryAsync<Guid>(participantsCommand)).ToList();

            if (!participantIds.Contains(currentUserId))
            {
                return TypedResults.Forbid();
            }

            var insertCommand = new CommandDefinition(
                sql,
                new { ChatId = chatId, SenderId = currentUserId, Content = trimmedContent },
                cancellationToken: ct);
            var inserted = await connection.QuerySingleAsync<InsertedMessageRow>(insertCommand);

            var messageDto = new MessageDto(
                inserted.Id,
                chatId,
                currentUserId,
                senderName,
                trimmedContent,
                inserted.CreatedAt);

            var participantUserIds = participantIds.Select(id => id.ToString()).ToList();
            await hubContext.Clients
                .Users(participantUserIds)
                .SendAsync(ChatHubEvents.ReceiveMessage, messageDto, ct);

            return TypedResults.Created($"/api/chats/{chatId}/messages/{inserted.Id}", messageDto);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.Error(ex, "Blad wysylania wiadomosci w czacie : {chatId}", chatId);
            return TypedResults.InternalServerError();
        }
    }

    private sealed record InsertedMessageRow(long Id, DateTime CreatedAt);
}
