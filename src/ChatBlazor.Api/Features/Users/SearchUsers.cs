using System.Security.Claims;
using ChatBlazor.Api.DataAccess;
using ChatBlazor.Api.Features.Presence;
using ChatBlazor.Api.Infrastructure;
using ChatBlazor.Contracts.Users;
using Dapper;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace ChatBlazor.Api.Features.Users;

internal static class SearchUsers
{
    private const string sql =
        """
        SELECT TOP 20
               u.Id       AS Id,
               u.UserName AS UserName
        FROM dbo.Users u
        WHERE u.Id <> @CurrentUserId
          AND u.NormalizedUserName LIKE @Pattern
        ORDER BY u.UserName
        """;

    private sealed record UserRow(Guid Id, string UserName);

    public static IEndpointRouteBuilder MapSearchUsers(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/users", Handle)
            .WithName(nameof(SearchUsers))
            .RequireAuthorization();

        return app;
    }

    private static async Task<Results<Ok<List<UserDto>>, InternalServerError>> Handle(
        [FromQuery] string? q,
        ClaimsPrincipal user,
        IDbConnectionFactory db,
        IPresenceTracker presence,
        Serilog.ILogger log,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(q))
            return TypedResults.Ok(new List<UserDto>());

        // Znaki specjalne LIKE traktujemy doslownie, zeby "%" czy "_" w wyszukiwaniu nie dzialaly jak wildcard
        var escaped = q.Trim().ToUpperInvariant()
            .Replace("[", "[[]")
            .Replace("%", "[%]")
            .Replace("_", "[_]");

        try
        {
            await using var connection = await db.CreateAsync(ct);

            var command = new CommandDefinition(sql, new { CurrentUserId = user.GetUserId(), Pattern = $"%{escaped}%" }, cancellationToken: ct);
            var rows = (await connection.QueryAsync<UserRow>(command)).ToList();

            var onlineUserIds = presence.GetOnlineUsers(rows.Select(r => r.Id));
            var result = rows
                .Select(r => new UserDto(r.Id, r.UserName, onlineUserIds.Contains(r.Id)))
                .ToList();

            return TypedResults.Ok(result);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.Error(ex, "Blad przy wyszukiwaniu uzytkownikow : {q}", q);
            return TypedResults.InternalServerError();
        }
    }
}
