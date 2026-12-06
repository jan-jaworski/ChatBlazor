using System.Security.Claims;
using ChatBlazor.Api.Infrastructure;
using ChatBlazor.Api.Options;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ChatBlazor.UnitTests;

public sealed class JwtTokenServiceTests
{
    private static JwtTokenService CreateService()
    {
        var options = Microsoft.Extensions.Options.Options.Create(new JwtOptions
        {
            SecretKey = "test-super-secret-key-at-least-32-chars!!",
            Issuer = "ChatBlazor.Api",
            Audience = "ChatBlazor.Clients",
            AccessTokenMinutes = 15,
            RefreshTokenDays = 7
        });

        return new JwtTokenService(options);
    }

    [Fact]
    public async Task CreateAccessToken_ContainsExpectedClaimsAndValidatesSignature()
    {
        var service = CreateService();
        var userId = Guid.NewGuid();
        const string userName = "jan_kowalski";
        const string email = "jan@example.com";

        var (token, expiresAt) = service.CreateAccessToken(userId, userName, email);

        Assert.False(string.IsNullOrWhiteSpace(token));
        Assert.True(expiresAt > DateTime.UtcNow);

        var handler = new JsonWebTokenHandler();
        var validation = await handler.ValidateTokenAsync(token, new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = "ChatBlazor.Api",
            ValidateAudience = true,
            ValidAudience = "ChatBlazor.Clients",
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = JwtTokenService.CreateSigningKey("test-super-secret-key-at-least-32-chars!!")
        });

        Assert.True(validation.IsValid);

        var jwt = handler.ReadJsonWebToken(token);
        Assert.Equal(userId.ToString(), jwt.GetClaim(JwtRegisteredClaimNames.Sub).Value);
        Assert.Equal(userName, jwt.GetClaim(JwtRegisteredClaimNames.UniqueName).Value);
        Assert.Equal(email, jwt.GetClaim(JwtRegisteredClaimNames.Email).Value);

        // JsonWebTokenHandler domyslnie zachowuje krotkie nazwy claimow (JwtBearer mapuje je na ClaimTypes.*)
        Assert.Equal(userId.ToString(), validation.ClaimsIdentity.FindFirst(JwtRegisteredClaimNames.Sub)?.Value);
        Assert.Equal(userName, validation.ClaimsIdentity.FindFirst(JwtRegisteredClaimNames.UniqueName)?.Value);
        Assert.Equal(email, validation.ClaimsIdentity.FindFirst(JwtRegisteredClaimNames.Email)?.Value);
    }

    [Fact]
    public void HashRefreshToken_IsDeterministicAndHas64HexChars()
    {
        const string token = "sample-refresh-token-value";

        var hash1 = JwtTokenService.HashRefreshToken(token);
        var hash2 = JwtTokenService.HashRefreshToken(token);
        var differentHash = JwtTokenService.HashRefreshToken("different-refresh-token-value");

        Assert.Equal(64, hash1.Length);
        Assert.Equal(hash1, hash2);
        Assert.NotEqual(hash1, differentHash);
        Assert.True(hash1.All(Uri.IsHexDigit));
    }

    [Fact]
    public void CreateRefreshToken_GeneratesUniqueTokens()
    {
        var tokens = Enumerable.Range(0, 100)
            .Select(_ => JwtTokenService.CreateRefreshToken())
            .ToList();

        Assert.All(tokens, t => Assert.False(string.IsNullOrWhiteSpace(t)));
        Assert.Equal(tokens.Count, tokens.Distinct().Count());
    }
}
