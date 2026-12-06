using ChatBlazor.Contracts.Users;

namespace ChatBlazor.Contracts.Auth;

public sealed record RegisterRequest(string UserName, string Email, string Password);

// Login przyjmuje nazwe uzytkownika albo e-mail
public sealed record LoginRequest(string Login, string Password);

// Web wysyla puste body (token w HttpOnly cookie), Mobile przekazuje token w body
public sealed record RefreshTokenRequest(string? RefreshToken);

// RefreshToken zwracany w JSON tylko dla klientow z naglowkiem X-Client-Type: mobile
public sealed record AuthResponse(string AccessToken, DateTime ExpiresAt, UserDto User, string? RefreshToken = null);
