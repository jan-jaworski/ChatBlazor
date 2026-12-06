using System.Net;
using System.Net.Http.Json;
using ChatBlazor.Contracts.Auth;

namespace ChatBlazor.IntegrationTests;

[Collection(ApiIntegrationCollection.Name)]
public sealed class AuthIntegrationTests(ApiTestFixture fixture) : IAsyncLifetime
{
    public Task InitializeAsync() => fixture.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Register_DuplicateUserNameOrEmail_ReturnsConflict()
    {
        using var client = fixture.CreateHttpsClient();

        var firstResponse = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest("anna_nowak", "anna@example.com", "Password123!"));

        Assert.Equal(HttpStatusCode.Created, firstResponse.StatusCode);

        var duplicateUserResponse = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest("anna_nowak", "inna@example.com", "Password123!"));

        Assert.Equal(HttpStatusCode.Conflict, duplicateUserResponse.StatusCode);

        var duplicateEmailResponse = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest("inna_osoba", "anna@example.com", "Password123!"));

        Assert.Equal(HttpStatusCode.Conflict, duplicateEmailResponse.StatusCode);
    }

    [Fact]
    public async Task Login_RefreshRotation_AndLogout_WorksEndToEnd()
    {
        using var client = fixture.CreateHttpsClient();
        client.DefaultRequestHeaders.Add("X-Client-Type", "mobile");

        await fixture.RegisterUserAsync(client, "marek", "marek@example.com", "Password123!");

        // Logowanie po e-mailu
        var loginResponse = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest("marek@example.com", "Password123!"));

        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);
        var loginAuth = await loginResponse.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(loginAuth);
        Assert.False(string.IsNullOrWhiteSpace(loginAuth.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(loginAuth.RefreshToken));

        var firstRefreshToken = loginAuth.RefreshToken;

        // Rotacja refresh tokena (wysylamy jawnie w body bez ciasteczek, zeby przetestowac konkretny token)
        using var mobileClient = fixture.CreateHttpsClient(handleCookies: false);
        mobileClient.DefaultRequestHeaders.Add("X-Client-Type", "mobile");

        var refreshResponse = await mobileClient.PostAsJsonAsync(
            "/api/auth/refresh",
            new RefreshTokenRequest(firstRefreshToken));

        Assert.Equal(HttpStatusCode.OK, refreshResponse.StatusCode);
        var refreshedAuth = await refreshResponse.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.NotNull(refreshedAuth);
        Assert.False(string.IsNullOrWhiteSpace(refreshedAuth.RefreshToken));
        Assert.NotEqual(firstRefreshToken, refreshedAuth.RefreshToken);

        // Stary refresh token musi zostac odrzucony po rotacji
        var reuseOldResponse = await mobileClient.PostAsJsonAsync(
            "/api/auth/refresh",
            new RefreshTokenRequest(firstRefreshToken));

        Assert.Equal(HttpStatusCode.Unauthorized, reuseOldResponse.StatusCode);

        // Wylogowanie uniewaznia aktualny refresh token
        var logoutResponse = await mobileClient.PostAsJsonAsync(
            "/api/auth/logout",
            new RefreshTokenRequest(refreshedAuth.RefreshToken));

        Assert.Equal(HttpStatusCode.NoContent, logoutResponse.StatusCode);

        var afterLogoutRefresh = await mobileClient.PostAsJsonAsync(
            "/api/auth/refresh",
            new RefreshTokenRequest(refreshedAuth.RefreshToken));

        Assert.Equal(HttpStatusCode.Unauthorized, afterLogoutRefresh.StatusCode);
    }
}
