using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using ChatBlazor.Contracts.Auth;
using Dapper;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace ChatBlazor.IntegrationTests;

[CollectionDefinition(Name)]
public sealed class ApiIntegrationCollection : ICollectionFixture<ApiTestFixture>
{
    public const string Name = "ApiIntegration";
}

public sealed class ApiTestFixture : WebApplicationFactory<Program>, IAsyncLifetime
{
    private const string DefaultConnectionString =
        "Server=127.0.0.1,1433;Database=ChatBlazor_Test;User Id=sa;Password=ChatBlazor_Dev123!;TrustServerCertificate=True;";

    private const string CleanupSql =
        """
        DELETE FROM dbo.Messages;
        DELETE FROM dbo.ChatParticipants;
        DELETE FROM dbo.Chats;
        DELETE FROM dbo.RefreshTokens;
        DELETE FROM dbo.Users;
        """;

    private readonly string _connectionString =
        Environment.GetEnvironmentVariable("TEST_DB_CONNECTION_STRING") ?? DefaultConnectionString;

    public string ConnectionString => _connectionString;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:ConnectionString"] = _connectionString,
                ["Jwt:SecretKey"] = "integration-tests-super-secret-key-min-32-chars!",
                ["Jwt:Issuer"] = "ChatBlazor.Api",
                ["Jwt:Audience"] = "ChatBlazor.Clients",
                ["Jwt:AccessTokenMinutes"] = "15",
                ["Jwt:RefreshTokenDays"] = "7",
                ["Cors:AllowedOrigins:0"] = "https://localhost"
            });
        });
    }

    // HTTPS wymagane, zeby CookieContainer przechowywal i wysylal ciasteczka Secure=true
    public HttpClient CreateHttpsClient(bool handleCookies = true)
        => CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = handleCookies
        });

    public async Task<AuthResponse> RegisterUserAsync(HttpClient client, string userName, string email, string password = "Password123!")
    {
        var response = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest(userName, email, password));
        response.EnsureSuccessStatusCode();

        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>();
        return auth ?? throw new InvalidOperationException("Brak odpowiedzi AuthResponse z /api/auth/register.");
    }

    public HttpClient CreateAuthenticatedClient(string accessToken)
    {
        var client = CreateHttpsClient(handleCookies: false);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    public async Task InitializeAsync()
    {
        var builder = new SqlConnectionStringBuilder(_connectionString);
        var databaseName = string.IsNullOrWhiteSpace(builder.InitialCatalog)
            ? "ChatBlazor_Test"
            : builder.InitialCatalog;

        var masterBuilder = new SqlConnectionStringBuilder(_connectionString)
        {
            InitialCatalog = "master"
        };

        var initSqlPath = FindInitScriptPath();
        var rawSql = await File.ReadAllTextAsync(initSqlPath);
        var scriptSql = rawSql.Replace("ChatBlazor", databaseName, StringComparison.Ordinal);
        var batches = Regex.Split(scriptSql, @"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase)
            .Select(b => b.Trim())
            .Where(b => !string.IsNullOrWhiteSpace(b))
            .ToList();

        if (batches.Count == 0)
        {
            return;
        }

        // Batche przed "USE [...]" (m.in. SET + CREATE DATABASE) na masterze, reszta w docelowej bazie
        var useBatchIndex = batches.FindIndex(b => b.Contains($"USE [{databaseName}]", StringComparison.OrdinalIgnoreCase));
        var masterBatches = useBatchIndex > 0 ? batches.Take(useBatchIndex) : batches.Take(1);
        var dbBatches = useBatchIndex > 0 ? batches.Skip(useBatchIndex) : batches.Skip(1);

        await using (var masterConnection = new SqlConnection(masterBuilder.ConnectionString))
        {
            await masterConnection.OpenAsync();
            foreach (var batch in masterBatches)
            {
                await masterConnection.ExecuteAsync(batch);
            }
        }

        await using var testConnection = new SqlConnection(_connectionString);
        await testConnection.OpenAsync();
        foreach (var batch in dbBatches)
        {
            await testConnection.ExecuteAsync(batch);
        }
    }

    public async Task ResetDatabaseAsync()
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await connection.ExecuteAsync(CleanupSql);
    }

    Task IAsyncLifetime.DisposeAsync() => base.DisposeAsync().AsTask();

    private static string FindInitScriptPath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "db", "init", "001_Init.sql");
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        throw new FileNotFoundException("Nie znaleziono skryptu db/init/001_Init.sql.");
    }
}
