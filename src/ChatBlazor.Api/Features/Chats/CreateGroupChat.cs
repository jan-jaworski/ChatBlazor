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

namespace ChatBlazor.Api.Features.Chats;

internal static class CreateGroupChat
{
    private const string sql =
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
        VALUES (@Id, 1, @Name, NULL)
        """;

    private const string insertParticipantSql =
        """
        INSERT INTO dbo.ChatParticipants (ChatId, UserId)
        VALUES (@ChatId, @UserId)
        """;

    public static IEndpointRouteBuilder MapCreateGroupChat(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/chats/group", Handle)
            .WithName(nameof(CreateGroupChat))
            .RequireAuthorization();

        return app;
    }

    private static async Task<Results<Created<ChatSummaryDto>, BadRequest<string>, InternalServerError>> Handle(
        CreateGroupChatRequest request,
        ClaimsPrincipal user,
        IDbConnectionFactory db,
        IPresenceTracker presence,
        IHubContext<ChatHub> hubContext,
        Serilog.ILogger log,
        CancellationToken ct)
    {
        var currentUserId = user.GetUserId();
        var trimmedName = request.Name?.Trim() ?? string.Empty;

        if (trimmedName.Length < 2 || trimmedName.Length > 100)
        {
            return TypedResults.BadRequest("Nazwa grupy musi mieć od 2 do 100 znaków.");
        }

        var otherParticipantIds = (request.ParticipantIds ?? [])
            .Where(id => id != Guid.Empty && id != currentUserId)
            .Distinct()
            .ToList();

        if (otherParticipantIds.Count < 2)
        {
            return TypedResults.BadRequest("Grupa musi mieć co najmniej 2 innych uczestników.");
        }

        try
        {
            await using var connection = await db.CreateAsync(ct);

            var allUserIds = new List<Guid>(otherParticipantIds.Count + 1) { currentUserId };
            allUserIds.AddRange(otherParticipantIds);

            var usersCommand = new CommandDefinition(sql, new { UserIds = allUserIds }, cancellationToken: ct);
            var users = (await connection.QueryAsync<UserRow>(usersCommand)).ToList();

            var existingUserIds = users.Select(u => u.Id).ToHashSet();
            if (otherParticipantIds.Any(id => !existingUserIds.Contains(id)))
            {
                return TypedResults.BadRequest("Niektórzy wskazani użytkownicy nie istnieją.");
            }

            var chatId = Guid.NewGuid();
            var participantParams = allUserIds
                .Select(id => new { ChatId = chatId, UserId = id })
                .ToList();

            await using var transaction = await connection.BeginTransactionAsync(ct);

            await connection.ExecuteAsync(new CommandDefinition(
                insertChatSql,
                new { Id = chatId, Name = trimmedName },
                transaction,
                cancellationToken: ct));

            await connection.ExecuteAsync(new CommandDefinition(
                insertParticipantSql,
                participantParams,
                transaction,
                cancellationToken: ct));

            await transaction.CommitAsync(ct);

            var onlineUsers = presence.GetOnlineUsers(allUserIds);
            var participants = users
                .Select(u => new UserDto(u.Id, u.UserName, onlineUsers.Contains(u.Id)))
                .ToList();

            var summary = new ChatSummaryDto(
                chatId,
                IsGroup: true,
                DisplayName: trimmedName,
                OtherUserId: null,
                IsOnline: otherParticipantIds.Any(onlineUsers.Contains),
                LastMessageContent: null,
                LastMessageAt: null,
                Participants: participants);

            var allUserIdStrings = allUserIds.Select(id => id.ToString()).ToList();
            await hubContext.Clients
                .Users(allUserIdStrings)
                .SendAsync(ChatHubEvents.ReceiveChatCreated, summary, ct);

            return TypedResults.Created($"/api/chats/{chatId}", summary);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.Error(ex, "Blad tworzenia czatu grupowego przez uzytkownika : {userId}", currentUserId);
            return TypedResults.InternalServerError();
        }
    }

    private sealed record UserRow(Guid Id, string UserName);
}
