using ChatBlazor.Api.DataAccess;
using ChatBlazor.Api.Features.Auth;
using ChatBlazor.Api.Features.Chats;
using ChatBlazor.Api.Features.Messages;
using ChatBlazor.Api.Features.Presence;
using ChatBlazor.Api.Features.Users;
using ChatBlazor.Api.Hubs;
using ChatBlazor.Api.Infrastructure;
using ChatBlazor.Api.Options;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Scalar.AspNetCore;
using Serilog;
using Serilog.Events;
using AspNetCorsOptions = Microsoft.AspNetCore.Cors.Infrastructure.CorsOptions;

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

builder.Services.AddCors();
builder.Services.AddOptions<AspNetCorsOptions>()
    .Configure<IOptions<CorsOptions>>((cors, corsOptions) =>
        cors.AddDefaultPolicy(policy => policy
            .WithOrigins(corsOptions.Value.AllowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials()));

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer();

builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<JwtOptions>>((options, jwtOptionsAccessor) =>
    {
        var jwt = jwtOptionsAccessor.Value;

        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Issuer,
            ValidateAudience = true,
            ValidAudience = jwt.Audience,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = JwtTokenService.CreateSigningKey(jwt.SecretKey)
        };

        // WebSockets w przegladarce nie wysylaja naglowka Authorization — SignalR przekazuje token w query stringu
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                if (!string.IsNullOrEmpty(accessToken)
                    && context.HttpContext.Request.Path.StartsWithSegments("/hubs/chat"))
                {
                    context.Token = accessToken;
                }

                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization();

builder.Services.AddSingleton<IDbConnectionFactory, SqlConnectionFactory>();
builder.Services.AddSingleton<IPresenceTracker, PresenceTracker>();
builder.Services.AddSingleton<JwtTokenService>();
builder.Services.AddSingleton<PasswordHasher<object>>();
builder.Services.AddSignalR();

var app = builder.Build();

app.UseSerilogRequestLogging();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.UseHttpsRedirection();
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();

// Auth
app.MapRegister();
app.MapLogin();
app.MapRefreshToken();
app.MapLogout();

// Users
app.MapSearchUsers();

// Chats
app.MapGetChats();
app.MapCreateDirectChat();
app.MapCreateGroupChat();

// Messages
app.MapGetChatMessages();
app.MapSendMessage();

// SignalR
app.MapHub<ChatHub>("/hubs/chat");

app.Run();

// Dla WebApplicationFactory<Program> w ChatBlazor.IntegrationTests
public partial class Program;
