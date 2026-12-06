namespace ChatBlazor.Api.Options;

internal sealed record CorsOptions
{
    public const string SectionName = "Cors";

    public required string[] AllowedOrigins { get; init; }
}
