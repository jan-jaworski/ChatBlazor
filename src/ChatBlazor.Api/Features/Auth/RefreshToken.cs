using System.Text.Json;
using ChatBlazor.Api.DataAccess;
using ChatBlazor.Api.Infrastructure;
using ChatBlazor.Contracts.Auth;
using Dapper;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ChatBlazor.Api.Features.Auth;

internal static class RefreshToken
{
    // UPDATE z warunkiem w WHERE jest atomowy - dwa rownoczesne odswiezenia tym samym tokenem nie przejda oba
    private const string revokeSql =
        """
        UPDATE dbo.RefreshTokens
        SET RevokedAt = SYSUTCDATETIME()
        OUTPUT inserted.UserId
        WHERE TokenHash = @TokenHash
          AND RevokedAt IS NULL
          AND ExpiresAt > SYSUTCDATETIME()
        """;

    private const string rotateSql =
        """
        INSERT INTO dbo.RefreshTokens (Id, UserId, TokenHash, ExpiresAt)
        VALUES (NEWID(), @UserId, @TokenHash, @ExpiresAt);

        SELECT u.Id       AS Id,
               u.UserName AS UserName,
               u.Email    AS Email
        FROM dbo.Users u
        WHERE u.Id = @UserId;
        """;

    private sealed record UserRow(Guid Id, string UserName, string Email);

    public static IEndpointRouteBuilder MapRefreshToken(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/auth/refresh", Handle)
            .WithName(nameof(RefreshToken));

        return app;
    }

    private static async Task<Results<Ok<AuthResponse>, UnauthorizedHttpResult, InternalServerError>> Handle(
        HttpContext http,
        IDbConnectionFactory db,
        JwtTokenService tokens,
        Serilog.ILogger log,
        CancellationToken ct)
    {
        // Web: HttpOnly cookie, Mobile: token w body
        var oldRefreshToken = http.Request.Cookies[JwtTokenService.RefreshTokenCookieName];
        if (string.IsNullOrWhiteSpace(oldRefreshToken)
            && http.Request.HasJsonContentType()
            && http.Request.ContentLength is not 0)
        {
            try
            {
                var body = await http.Request.ReadFromJsonAsync<RefreshTokenRequest>(ct);
                oldRefreshToken = body?.RefreshToken;
            }
            catch (JsonException)
            {
                // Puste lub niepoprawne body traktujemy jak brak tokena
            }
        }

        if (string.IsNullOrWhiteSpace(oldRefreshToken))
            return TypedResults.Unauthorized();

        try
        {
            await using var connection = await db.CreateAsync(ct);
            await using var transaction = await connection.BeginTransactionAsync(ct);

            var revokeCommand = new CommandDefinition(revokeSql, new { TokenHash = JwtTokenService.HashRefreshToken(oldRefreshToken) }, transaction, cancellationToken: ct);
            var userId = await connection.QuerySingleOrDefaultAsync<Guid?>(revokeCommand);

            if (userId is null)
            {
                JwtTokenService.DeleteRefreshTokenCookie(http.Response);
                return TypedResults.Unauthorized();
            }

            var newRefreshToken = JwtTokenService.CreateRefreshToken();
            var refreshTokenExpiresAt = tokens.GetRefreshTokenExpiresAt();

            var rotateCommand = new CommandDefinition(rotateSql, new
            {
                UserId = userId.Value,
                TokenHash = JwtTokenService.HashRefreshToken(newRefreshToken),
                ExpiresAt = refreshTokenExpiresAt
            }, transaction, cancellationToken: ct);
            var user = await connection.QuerySingleAsync<UserRow>(rotateCommand);

            await transaction.CommitAsync(ct);

            return TypedResults.Ok(tokens.CreateAuthResponse(http, user.Id, user.UserName, user.Email, newRefreshToken, refreshTokenExpiresAt));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.Error(ex, "Blad przy odswiezaniu tokena");
            return TypedResults.InternalServerError();
        }
    }
}
