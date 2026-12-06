namespace ChatBlazor.Api.Options;

internal sealed record JwtOptions
{
    // SecretKey tylko w dotnet user-secrets / zmiennej srodowiskowej Jwt__SecretKey (min. 32 znaki dla HS256)
    public const string SectionName = "Jwt";

    public required string SecretKey { get; init; }
    public required string Issuer { get; init; }
    public required string Audience { get; init; }
    public int AccessTokenMinutes { get; init; } = 15;
    public int RefreshTokenDays { get; init; } = 7;
}
