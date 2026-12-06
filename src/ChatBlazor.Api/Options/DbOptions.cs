namespace ChatBlazor.Api.Options;

internal sealed record DbOptions
{
    // Dev: dotnet user-secrets, w kontenerze: zmienna srodowiskowa Database__ConnectionString
    public const string SectionName = "Database";

    public required string ConnectionString { get; init; }
}
