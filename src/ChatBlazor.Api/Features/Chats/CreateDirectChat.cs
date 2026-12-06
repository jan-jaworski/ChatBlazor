using System.Security.Claims;
using ChatBlazor.Api.DataAccess;
using ChatBlazor.Api.Features.Presence;
using ChatBlazor.Api.Hubs;
using ChatBlazor.Api.Infrastructure;
using ChatBlazor.Contracts.Chats;
using ChatBlazor.Contracts.Hub;
using ChatBlazor.Contracts.Users;
using Dapper;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.SqlClient;

namespace ChatBlazor.Api.Features.Chats;

internal static class CreateDirectChat
{
    private const string sql =
        """
        SELECT c.Id         AS Id,
               lm.Content   AS LastMessageContent,
               lm.CreatedAt AS LastMessageAt
        FROM dbo.Chats c
            OUTER APPLY (
                SELECT TOP 1 m.Content, m.CreatedAt
                FROM dbo.Messages m
                WHERE m.ChatId = c.Id
                ORDER BY m.Id DESC
            ) lm
        WHERE c.DirectKey = @DirectKey
        """;

    private const string usersSql =
        """
        SELECT u.Id       AS Id,
               u.UserName AS UserName
        FROM dbo.Users u
        WHERE u.Id IN @UserIds
        ORDER BY u.UserName
        """;

    private const string insertChatSql =
        """
        INSERT INTO dbo.Chats (Id, IsGroup, Name, DirectKey)
        VALUES (@Id, 0, NULL, @DirectKey)
        """;

    private const string insertParticipantsSql =
        """
        INSERT INTO dbo.ChatParticipants (ChatId, UserId)
        VALUES (@ChatId, @CurrentUserId),
               (@ChatId, @OtherUserId)
        """;

    public static IEndpointRouteBuilder MapCreateDirectChat(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/chats/direct", Handle)
            .WithName(nameof(CreateDirectChat))
            .RequireAuthorization();

        return app;
    }

    private static async Task<Results<Ok<ChatSummaryDto>, BadRequest<string>, NotFound<string>, InternalServerError>> Handle(
        CreateDirectChatRequest request,
        ClaimsPrincipal user,
        IDbConnectionFactory db,
        IPresenceTracker presence,
        IHubContext<ChatHub> hubContext,
        Serilog.ILogger log,
        CancellationToken ct)
    {
        var currentUserId = user.GetUserId();

        if (request.OtherUserId == Guid.Empty)
        {
            return TypedResults.BadRequest("Nieprawidłowy identyfikator użytkownika.");
        }

        if (request.OtherUserId == currentUserId)
        {
            return TypedResults.BadRequest("Nie można utworzyć czatu z samym sobą.");
        }

        try
        {
            await using var connection = await db.CreateAsync(ct);

            var usersCommand = new CommandDefinition(
                usersSql,
                new { UserIds = new[] { currentUserId, request.OtherUserId } },
                cancellationToken: ct);
            var users = (await connection.QueryAsync<UserRow>(usersCommand)).ToList();

            var otherUser = users.FirstOrDefault(u => u.Id == request.OtherUserId);
            if (otherUser is null)
            {
                return TypedResults.NotFound("Nie znaleziono wskazanego użytkownika.");
            }

            var currentUserName = users.FirstOrDefault(u => u.Id == currentUserId)?.UserName ?? user.GetUserName();
            var directKey = DirectKeyHelper.Build(currentUserId, request.OtherUserId);

            var existing = await connection.QuerySingleOrDefaultAsync<DirectChatRow>(
                new CommandDefinition(sql, new { DirectKey = directKey }, cancellationToken: ct));

            var isNewlyCreated = false;
            Guid chatId;
            string? lastMessageContent = null;
            DateTime? lastMessageAt = null;

            if (existing is not null)
            {
                chatId = existing.Id;
                lastMessageContent = existing.LastMessageContent;
                lastMessageAt = existing.LastMessageAt;
            }
            else
            {
                chatId = Guid.NewGuid();
                await using var transaction = await connection.BeginTransactionAsync(ct);

                try
                {
                    await connection.ExecuteAsync(new CommandDefinition(
                        insertChatSql,
                        new { Id = chatId, DirectKey = directKey },
                        transaction,
                        cancellationToken: ct));

                    await connection.ExecuteAsync(new CommandDefinition(
                        insertParticipantsSql,
                        new { ChatId = chatId, CurrentUserId = currentUserId, OtherUserId = request.OtherUserId },
                        transaction,
                        cancellationToken: ct));

                    await transaction.CommitAsync(ct);
                    isNewlyCreated = true;
                }
                catch (SqlException ex) when (ex.Number is 2601 or 2627)
                {
                    // Wyscig przy rownoleglym tworzeniu tego samego czatu 1-na-1 — pobieramy istniejacy rekord
                    await transaction.RollbackAsync(ct);

                    var racedChat = await connection.QuerySingleAsync<DirectChatRow>(
                        new CommandDefinition(sql, new { DirectKey = directKey }, cancellationToken: ct));

                    chatId = racedChat.Id;
                    lastMessageContent = racedChat.LastMessageContent;
                    lastMessageAt = racedChat.LastMessageAt;
                }
            }

            var onlineUsers = presence.GetOnlineUsers([currentUserId, otherUser.Id]);
            var participants = users
                .Select(u => new UserDto(u.Id, u.UserName, onlineUsers.Contains(u.Id)))
                .ToList();

            var summary = new ChatSummaryDto(
                chatId,
                IsGroup: false,
                DisplayName: otherUser.UserName,
                OtherUserId: otherUser.Id,
                IsOnline: onlineUsers.Contains(otherUser.Id),
                LastMessageContent: lastMessageContent,
                LastMessageAt: lastMessageAt,
                Participants: participants);

            if (isNewlyCreated)
            {
                var recipientSummary = new ChatSummaryDto(
                    chatId,
                    IsGroup: false,
                    DisplayName: currentUserName,
                    OtherUserId: currentUserId,
                    IsOnline: onlineUsers.Contains(currentUserId),
                    LastMessageContent: null,
                    LastMessageAt: null,
                    Participants: participants);

                await hubContext.Clients
                    .User(otherUser.Id.ToString())
                    .SendAsync(ChatHubEvents.ReceiveChatCreated, recipientSummary, ct);
            }

            return TypedResults.Ok(summary);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.Error(ex, "Blad tworzenia czatu 1-na-1 dla uzytkownikow : {userId}, {otherUserId}", currentUserId, request.OtherUserId);
            return TypedResults.InternalServerError();
        }
    }

    private sealed record UserRow(Guid Id, string UserName);

    private sealed record DirectChatRow(Guid Id, string? LastMessageContent, DateTime? LastMessageAt);
}
