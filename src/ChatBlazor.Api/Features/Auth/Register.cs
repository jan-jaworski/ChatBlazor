using System.Net.Mail;
using ChatBlazor.Api.DataAccess;
using ChatBlazor.Api.Infrastructure;
using ChatBlazor.Contracts.Auth;
using Dapper;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;

namespace ChatBlazor.Api.Features.Auth;

internal static class Register
{
    // Uzytkownik i jego pierwszy refresh token zapisywane razem albo wcale
    private const string sql =
        """
        SET XACT_ABORT ON;
        BEGIN TRANSACTION;

        INSERT INTO dbo.Users (Id, UserName, NormalizedUserName, Email, NormalizedEmail, PasswordHash)
        VALUES (@UserId, @UserName, @NormalizedUserName, @Email, @NormalizedEmail, @PasswordHash);

        INSERT INTO dbo.RefreshTokens (Id, UserId, TokenHash, ExpiresAt)
        VALUES (NEWID(), @UserId, @TokenHash, @ExpiresAt);

        COMMIT TRANSACTION;
        """;

    public static IEndpointRouteBuilder MapRegister(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/auth/register", Handle)
            .WithName(nameof(Register));

        return app;
    }

    private static async Task<Results<Created<AuthResponse>, BadRequest<string>, Conflict<string>, InternalServerError>> Handle(
        RegisterRequest request,
        HttpContext http,
        IDbConnectionFactory db,
        JwtTokenService tokens,
        PasswordHasher<object> passwordHasher,
        Serilog.ILogger log,
        CancellationToken ct)
    {
        var userName = request.UserName?.Trim() ?? "";
        var email = request.Email?.Trim() ?? "";

        if (userName.Length is < 3 or > 64)
            return TypedResults.BadRequest("Nazwa uzytkownika musi miec od 3 do 64 znakow");
        if (email.Length > 256 || !MailAddress.TryCreate(email, out var address) || address.Address != email)
            return TypedResults.BadRequest("Niepoprawny adres e-mail");
        if (request.Password is null || request.Password.Length < 8)
            return TypedResults.BadRequest("Haslo musi miec co najmniej 8 znakow");

        var userId = Guid.NewGuid();
        var refreshToken = JwtTokenService.CreateRefreshToken();
        var refreshTokenExpiresAt = tokens.GetRefreshTokenExpiresAt();

        try
        {
            await using var connection = await db.CreateAsync(ct);

            var command = new CommandDefinition(sql, new
            {
                UserId = userId,
                UserName = userName,
                NormalizedUserName = userName.ToUpperInvariant(),
                Email = email,
                NormalizedEmail = email.ToUpperInvariant(),
                PasswordHash = passwordHasher.HashPassword(null!, request.Password),
                TokenHash = JwtTokenService.HashRefreshToken(refreshToken),
                ExpiresAt = refreshTokenExpiresAt
            }, cancellationToken: ct);
            await connection.ExecuteAsync(command);

            log.Information("Zarejestrowano uzytkownika : {userName}", userName);

            var response = tokens.CreateAuthResponse(http, userId, userName, email, refreshToken, refreshTokenExpiresAt);
            return TypedResults.Created((string?)null, response);
        }
        // Unikalne indeksy UX_Users_* chronia tez przed wyscigiem dwoch rownoczesnych rejestracji
        catch (SqlException ex) when (ex.Number is 2601 or 2627)
        {
            return ex.Message.Contains("UX_Users_NormalizedEmail")
                ? TypedResults.Conflict("Ten adres e-mail jest juz zajety")
                : TypedResults.Conflict("Ta nazwa uzytkownika jest juz zajeta");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.Error(ex, "Blad przy rejestracji uzytkownika : {userName}", userName);
            return TypedResults.InternalServerError();
        }
    }
}
