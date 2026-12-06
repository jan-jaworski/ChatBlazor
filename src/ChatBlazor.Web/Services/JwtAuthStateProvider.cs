using System.Security.Claims;
using System.Text.Json;
using ChatBlazor.Contracts.Auth;
using Microsoft.AspNetCore.Components.Authorization;

namespace ChatBlazor.Web.Services;

public sealed class JwtAuthStateProvider(TokenStore tokenStore, TokenRefreshService refreshService) : AuthenticationStateProvider
{
    private static readonly AuthenticationState AnonymousState = new(new ClaimsPrincipal(new ClaimsIdentity()));
    private bool _initialized;

    public override async Task<AuthenticationState> GetAuthenticationStateAsync()
    {
        if (!_initialized)
        {
            _initialized = true;
            if (!tokenStore.HasValidToken)
            {
                await refreshService.TryRefreshAsync();
            }
        }

        if (string.IsNullOrWhiteSpace(tokenStore.AccessToken))
        {
            return AnonymousState;
        }

        return BuildAuthenticationState(tokenStore.AccessToken);
    }

    public void NotifyAuthenticated(AuthResponse auth)
    {
        _initialized = true;
        tokenStore.SetToken(auth.AccessToken, auth.ExpiresAt, auth.User);
        NotifyAuthenticationStateChanged(Task.FromResult(BuildAuthenticationState(auth.AccessToken)));
    }

    public void NotifyLoggedOut()
    {
        _initialized = true;
        tokenStore.Clear();
        NotifyAuthenticationStateChanged(Task.FromResult(AnonymousState));
    }

    private static AuthenticationState BuildAuthenticationState(string jwt)
    {
        var claims = ParseClaimsFromJwt(jwt);
        if (claims.Count == 0)
        {
            return AnonymousState;
        }

        // Sprawdzamy czy token nie wygasl na podstawie claimu exp
        var expClaim = claims.FirstOrDefault(c => c.Type == "exp");
        if (expClaim is not null && long.TryParse(expClaim.Value, out var expSeconds))
        {
            var expiresUtc = DateTimeOffset.FromUnixTimeSeconds(expSeconds);
            if (expiresUtc <= DateTimeOffset.UtcNow)
            {
                return AnonymousState;
            }
        }

        var identity = new ClaimsIdentity(claims, authenticationType: "jwt");
        return new AuthenticationState(new ClaimsPrincipal(identity));
    }

    private static List<Claim> ParseClaimsFromJwt(string jwt)
    {
        var parts = jwt.Split('.');
        if (parts.Length < 2)
        {
            return [];
        }

        try
        {
            var payloadBytes = DecodeBase64Url(parts[1]);
            using var document = JsonDocument.Parse(payloadBytes);
            var claims = new List<Claim>();

            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (property.Value.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in property.Value.EnumerateArray())
                    {
                        AddClaimWithStandardMapping(claims, property.Name, item.ToString());
                    }
                }
                else
                {
                    AddClaimWithStandardMapping(claims, property.Name, property.Value.ToString());
                }
            }

            return claims;
        }
        catch (Exception)
        {
            return [];
        }
    }

    private static void AddClaimWithStandardMapping(List<Claim> claims, string type, string value)
    {
        claims.Add(new Claim(type, value));

        // Mapowanie standardowych nazw JWT na ClaimTypes, zeby Identity.Name i NameIdentifier dzialaly w Blazorze
        if (type == "sub")
        {
            claims.Add(new Claim(ClaimTypes.NameIdentifier, value));
        }
        else if (type is "unique_name" or "name")
        {
            claims.Add(new Claim(ClaimTypes.Name, value));
        }
        else if (type == "email")
        {
            claims.Add(new Claim(ClaimTypes.Email, value));
        }
    }

    private static byte[] DecodeBase64Url(string input)
    {
        var base64 = input.Replace('-', '+').Replace('_', '/');
        var padding = base64.Length % 4;
        if (padding == 2)
        {
            base64 += "==";
        }
        else if (padding == 3)
        {
            base64 += "=";
        }

        return Convert.FromBase64String(base64);
    }
}
