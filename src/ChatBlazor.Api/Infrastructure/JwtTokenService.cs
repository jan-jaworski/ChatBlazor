using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using ChatBlazor.Api.Options;
using ChatBlazor.Contracts.Auth;
using ChatBlazor.Contracts.Users;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ChatBlazor.Api.Infrastructure;

internal sealed class JwtTokenService(IOptions<JwtOptions> jwtOptions)
{
    public const string RefreshTokenCookieName = "refresh_token";
    public const string ClientTypeHeader = "X-Client-Type";
    public const string MobileClientType = "mobile";

    // Ten sam klucz musi byc uzyty w AddJwtBearer (TokenValidationParameters.IssuerSigningKey)
    public static SymmetricSecurityKey CreateSigningKey(string secretKey)
        =>
        new(Encoding.UTF8.GetBytes(secretKey));

    public DateTime GetRefreshTokenExpiresAt()
        =>
        DateTime.UtcNow.AddDays(jwtOptions.Value.RefreshTokenDays);

    public static string CreateRefreshToken()
        =>
        Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(64));

    // W bazie trzymamy tylko hash (CHAR(64)), wiec wyciek tabeli nie daje dzialajacych tokenow
    public static string HashRefreshToken(string refreshToken)
        =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(refreshToken)));

    public (string AccessToken, DateTime ExpiresAt) CreateAccessToken(Guid userId, string userName, string email)
    {
        var options = jwtOptions.Value;
        var expiresAt = DateTime.UtcNow.AddMinutes(options.AccessTokenMinutes);

        // Krotkie nazwy claimow (sub, unique_name, email) - JwtBearer mapuje je na ClaimTypes.NameIdentifier / Name / Email
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = options.Issuer,
            Audience = options.Audience,
            Expires = expiresAt,
            SigningCredentials = new SigningCredentials(CreateSigningKey(options.SecretKey), SecurityAlgorithms.HmacSha256),
            Claims = new Dictionary<string, object>
            {
                [JwtRegisteredClaimNames.Sub] = userId.ToString(),
                [JwtRegisteredClaimNames.UniqueName] = userName,
                [JwtRegisteredClaimNames.Email] = email,
                [JwtRegisteredClaimNames.Jti] = Guid.NewGuid().ToString()
            }
        };

        return (new JsonWebTokenHandler().CreateToken(descriptor), expiresAt);
    }

    // Wywolywac dopiero po zapisaniu hasha refresh tokena w bazie
    public AuthResponse CreateAuthResponse(HttpContext http, Guid userId, string userName, string email, string refreshToken, DateTime refreshTokenExpiresAt)
    {
        var (accessToken, expiresAt) = CreateAccessToken(userId, userName, email);
        AppendRefreshTokenCookie(http.Response, refreshToken, refreshTokenExpiresAt);

        // Web dostaje refresh token tylko w HttpOnly cookie, Mobile (bez cookie) dodatkowo w JSON
        var refreshTokenForBody = IsMobileClient(http.Request) ? refreshToken : null;

        return new AuthResponse(accessToken, expiresAt, new UserDto(userId, userName, false), refreshTokenForBody);
    }

    public static bool IsMobileClient(HttpRequest request)
        =>
        string.Equals(request.Headers[ClientTypeHeader], MobileClientType, StringComparison.OrdinalIgnoreCase);

    public static void AppendRefreshTokenCookie(HttpResponse response, string refreshToken, DateTime expiresAt)
        =>
        response.Cookies.Append(RefreshTokenCookieName, refreshToken, CreateCookieOptions(expiresAt));

    public static void DeleteRefreshTokenCookie(HttpResponse response)
        =>
        response.Cookies.Delete(RefreshTokenCookieName, CreateCookieOptions(null));

    // SameSite=None, bo Web (localhost:7200) i API (localhost:7100) to rozne originy; wymaga Secure
    private static CookieOptions CreateCookieOptions(DateTime? expiresAt)
        =>
        new()
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.None,
            Path = "/api/auth",
            Expires = expiresAt
        };
}
