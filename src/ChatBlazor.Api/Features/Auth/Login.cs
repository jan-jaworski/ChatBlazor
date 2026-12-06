using ChatBlazor.Api.DataAccess;
using ChatBlazor.Api.Infrastructure;
using ChatBlazor.Contracts.Auth;
using Dapper;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;

namespace ChatBlazor.Api.Features.Auth;

internal static class Login
{
    private const string selectUserSql =
        """
        SELECT u.Id           AS Id,
               u.UserName     AS UserName,
               u.Email        AS Email,
               u.PasswordHash AS PasswordHash
        FROM dbo.Users u
        WHERE u.NormalizedUserName = @NormalizedLogin
           OR u.NormalizedEmail    = @NormalizedLogin
        """;

    private const string insertRefreshTokenSql =
        """
        INSERT INTO dbo.RefreshTokens (Id, UserId, TokenHash, ExpiresAt)
        VALUES (NEWID(), @UserId, @TokenHash, @ExpiresAt)
        """;

    private sealed record UserRow(Guid Id, string UserName, string Email, string PasswordHash);

    public static IEndpointRouteBuilder MapLogin(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/auth/login", Handle)
            .WithName(nameof(Login));

        return app;
    }

    private static async Task<Results<Ok<AuthResponse>, BadRequest<string>, UnauthorizedHttpResult, InternalServerError>> Handle(
        LoginRequest request,
        HttpContext http,
        IDbConnectionFactory db,
        JwtTokenService tokens,
        PasswordHasher<object> passwordHasher,
        Serilog.ILogger log,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Login) || string.IsNullOrEmpty(request.Password))
            return TypedResults.BadRequest("Podaj login (nazwe uzytkownika lub e-mail) i haslo");

        try
        {
            await using var connection = await db.CreateAsync(ct);

            var selectCommand = new CommandDefinition(selectUserSql, new { NormalizedLogin = request.Login.Trim().ToUpperInvariant() }, cancellationToken: ct);
            var user = await connection.QuerySingleOrDefaultAsync<UserRow>(selectCommand);

            if (user is null || passwordHasher.VerifyHashedPassword(null!, user.PasswordHash, request.Password) == PasswordVerificationResult.Failed)
                return TypedResults.Unauthorized();

            var refreshToken = JwtTokenService.CreateRefreshToken();
            var refreshTokenExpiresAt = tokens.GetRefreshTokenExpiresAt();

            var insertCommand = new CommandDefinition(insertRefreshTokenSql, new
            {
                UserId = user.Id,
                TokenHash = JwtTokenService.HashRefreshToken(refreshToken),
                ExpiresAt = refreshTokenExpiresAt
            }, cancellationToken: ct);
            await connection.ExecuteAsync(insertCommand);

            log.Information("Zalogowano uzytkownika : {userName}", user.UserName);

            return TypedResults.Ok(tokens.CreateAuthResponse(http, user.Id, user.UserName, user.Email, refreshToken, refreshTokenExpiresAt));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.Error(ex, "Blad przy logowaniu");
            return TypedResults.InternalServerError();
        }
    }
}
