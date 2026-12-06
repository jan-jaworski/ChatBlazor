using System.Net.Http.Json;
using ChatBlazor.Contracts.Auth;
using Microsoft.AspNetCore.Components.WebAssembly.Http;

namespace ChatBlazor.Web.Services;

// Osobny HttpClient bez AuthMessageHandler, zeby uniknac rekurencji przy 401 z /api/auth/refresh
public sealed class TokenRefreshService(TokenStore tokenStore, string apiBaseUrl) : IDisposable
{
    private readonly HttpClient _httpClient = new() { BaseAddress = new Uri(apiBaseUrl) };
    private readonly SemaphoreSlim _refreshLock = new(1, 1);

    public async Task<AuthResponse?> TryRefreshAsync(string? failedAccessToken = null, CancellationToken ct = default)
    {
        await _refreshLock.WaitAsync(ct);
        try
        {
            // Jesli inny rownolegly request juz odswiezyl token, nie robimy drugiego wywolania
            if (failedAccessToken is not null
                && !string.Equals(tokenStore.AccessToken, failedAccessToken, StringComparison.Ordinal)
                && tokenStore.HasValidToken)
            {
                return tokenStore.CurrentUser is not null
                    ? new AuthResponse(tokenStore.AccessToken!, tokenStore.ExpiresAt, tokenStore.CurrentUser)
                    : null;
            }

            using var request = new HttpRequestMessage(HttpMethod.Post, "api/auth/refresh")
            {
                Content = JsonContent.Create(new RefreshTokenRequest(null))
            };
            request.SetBrowserRequestCredentials(BrowserRequestCredentials.Include);

            using var response = await _httpClient.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                tokenStore.Clear();
                return null;
            }

            var auth = await response.Content.ReadFromJsonAsync<AuthResponse>(cancellationToken: ct);
            if (auth is null)
            {
                tokenStore.Clear();
                return null;
            }

            tokenStore.SetToken(auth.AccessToken, auth.ExpiresAt, auth.User);
            return auth;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            tokenStore.Clear();
            return null;
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    public void Dispose()
    {
        _refreshLock.Dispose();
        _httpClient.Dispose();
    }
}
