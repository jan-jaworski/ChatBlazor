using ChatBlazor.Contracts.Users;

namespace ChatBlazor.Web.Services;

// Access Token trzymany wylacznie w pamieci (nigdy w localStorage), zeby ograniczyc ryzyko XSS
public sealed class TokenStore
{
    public string? AccessToken { get; private set; }
    public DateTime ExpiresAt { get; private set; }
    public UserDto? CurrentUser { get; private set; }

    public bool HasValidToken =>
        !string.IsNullOrWhiteSpace(AccessToken) && ExpiresAt > DateTime.UtcNow.AddSeconds(30);

    public void SetToken(string accessToken, DateTime expiresAt, UserDto? user = null)
    {
        AccessToken = accessToken;
        ExpiresAt = expiresAt;
        if (user is not null)
        {
            CurrentUser = user;
        }
    }

    public void Clear()
    {
        AccessToken = null;
        ExpiresAt = DateTime.MinValue;
        CurrentUser = null;
    }
}
