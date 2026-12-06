using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Components.WebAssembly.Http;

namespace ChatBlazor.Web.Services;

public sealed class AuthMessageHandler(TokenStore tokenStore, TokenRefreshService refreshService) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        request.SetBrowserRequestCredentials(BrowserRequestCredentials.Include);

        var usedToken = tokenStore.AccessToken;
        if (!string.IsNullOrWhiteSpace(usedToken))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", usedToken);
        }

        // Buforujemy body przed wyslaniem, zeby moc ponowic request po ewentualnym 401 i odswiezeniu tokena
        byte[]? bufferedContent = null;
        MediaTypeHeaderValue? contentType = null;
        if (request.Content is not null)
        {
            bufferedContent = await request.Content.ReadAsByteArrayAsync(ct);
            contentType = request.Content.Headers.ContentType;
        }

        var response = await base.SendAsync(request, ct);

        if (response.StatusCode != HttpStatusCode.Unauthorized || IsAuthEndpoint(request.RequestUri))
        {
            return response;
        }

        var refreshed = await refreshService.TryRefreshAsync(usedToken, ct);
        if (refreshed is null || string.IsNullOrWhiteSpace(tokenStore.AccessToken))
        {
            return response;
        }

        response.Dispose();

        using var retryRequest = CloneRequest(request, bufferedContent, contentType, tokenStore.AccessToken);
        return await base.SendAsync(retryRequest, ct);
    }

    private static bool IsAuthEndpoint(Uri? uri)
    {
        var path = uri?.AbsolutePath;
        if (string.IsNullOrEmpty(path))
        {
            return false;
        }

        return path.EndsWith("/api/auth/login", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith("/api/auth/register", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith("/api/auth/refresh", StringComparison.OrdinalIgnoreCase);
    }

    private static HttpRequestMessage CloneRequest(
        HttpRequestMessage original,
        byte[]? bufferedContent,
        MediaTypeHeaderValue? contentType,
        string newAccessToken)
    {
        var clone = new HttpRequestMessage(original.Method, original.RequestUri);
        clone.SetBrowserRequestCredentials(BrowserRequestCredentials.Include);

        foreach (var header in original.Headers)
        {
            if (!string.Equals(header.Key, "Authorization", StringComparison.OrdinalIgnoreCase))
            {
                clone.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }
        }

        clone.Headers.Authorization = new AuthenticationHeaderValue("Bearer", newAccessToken);

        if (bufferedContent is not null)
        {
            clone.Content = new ByteArrayContent(bufferedContent);
            if (contentType is not null)
            {
                clone.Content.Headers.ContentType = contentType;
            }
        }

        return clone;
    }
}
