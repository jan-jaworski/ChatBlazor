using ChatBlazor.Api.DataAccess;
using ChatBlazor.Api.Options;
using Scalar.AspNetCore;
using Serilog;
using Serilog.Events;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSerilog(lc => lc
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .WriteTo.Console());

builder.Services.AddOpenApi();

builder.Services.AddOptions<DbOptions>()
    .BindConfiguration(DbOptions.SectionName)
    .Validate(o => !string.IsNullOrWhiteSpace(o.ConnectionString),
        $"Brak {DbOptions.SectionName}:ConnectionString (env: {DbOptions.SectionName}__ConnectionString)")
    .ValidateOnStart();

builder.Services.AddOptions<JwtOptions>()
    .BindConfiguration(JwtOptions.SectionName)
    .Validate(o => !string.IsNullOrWhiteSpace(o.SecretKey) && o.SecretKey.Length >= 32,
        $"Brak {JwtOptions.SectionName}:SecretKey lub klucz krotszy niz 32 znaki (env: {JwtOptions.SectionName}__SecretKey)")
    .Validate(o => !string.IsNullOrWhiteSpace(o.Issuer) && !string.IsNullOrWhiteSpace(o.Audience),
        $"Brak {JwtOptions.SectionName}:Issuer lub {JwtOptions.SectionName}:Audience")
    .ValidateOnStart();

builder.Services.AddOptions<CorsOptions>()
    .BindConfiguration(CorsOptions.SectionName)
    .Validate(o => o.AllowedOrigins is { Length: > 0 },
        $"Brak {CorsOptions.SectionName}:AllowedOrigins")
    .ValidateOnStart();

builder.Services.AddSingleton<IDbConnectionFactory, SqlConnectionFactory>();

// Etap 2: CORS, JWT + SignalR, PresenceTracker, JwtTokenService, PasswordHasher, mapowanie slice'ow

var app = builder.Build();

app.UseSerilogRequestLogging();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.UseHttpsRedirection();

app.Run();

// Dla WebApplicationFactory<Program> w ChatBlazor.IntegrationTests
public partial class Program;
