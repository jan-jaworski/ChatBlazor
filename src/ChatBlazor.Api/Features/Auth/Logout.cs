using System.Text.Json;
using ChatBlazor.Api.DataAccess;
using ChatBlazor.Api.Infrastructure;
using ChatBlazor.Contracts.Auth;
using Dapper;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ChatBlazor.Api.Features.Auth;

internal static class Logout
{
    private const string sql =
        """
        UPDATE dbo.RefreshTokens
        SET RevokedAt = SYSUTCDATETIME()
        WHERE TokenHash = @TokenHash
          AND RevokedAt IS NULL
        """;

    public static IEndpointRouteBuilder MapLogout(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/auth/logout", Handle)
            .WithName(nameof(Logout));

        return app;
    }

    private static async Task<Results<NoContent, InternalServerError>> Handle(
        HttpContext http,
        IDbConnectionFactory db,
        Serilog.ILogger log,
        CancellationToken ct)
    {
        var refreshToken = http.Request.Cookies[JwtTokenService.RefreshTokenCookieName];
        if (string.IsNullOrWhiteSpace(refreshToken)
            && http.Request.HasJsonContentType()
            && http.Request.ContentLength is not 0)
        {
            try
            {
                var body = await http.Request.ReadFromJsonAsync<RefreshTokenRequest>(ct);
                refreshToken = body?.RefreshToken;
            }
            catch (JsonException)
            {
                // Puste lub niepoprawne body traktujemy jak brak tokena
            }
        }

        JwtTokenService.DeleteRefreshTokenCookie(http.Response);

        if (string.IsNullOrWhiteSpace(refreshToken))
            return TypedResults.NoContent();

        try
        {
            await using var connection = await db.CreateAsync(ct);

            var command = new CommandDefinition(sql, new { TokenHash = JwtTokenService.HashRefreshToken(refreshToken) }, cancellationToken: ct);
            await connection.ExecuteAsync(command);

            return TypedResults.NoContent();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.Error(ex, "Blad przy wylogowaniu");
            return TypedResults.InternalServerError();
        }
    }
}
