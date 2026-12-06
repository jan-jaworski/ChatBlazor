using System.Security.Claims;

namespace ChatBlazor.Api.Infrastructure;

internal static class ClaimsPrincipalExtensions
{
    // Wolac tylko na endpointach/hubie z [Authorize] — brak claimu oznacza blad konfiguracji JWT
    public static Guid GetUserId(this ClaimsPrincipal user)
    {
        var value = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");

        return Guid.TryParse(value, out var userId)
            ? userId
            : throw new InvalidOperationException("Brak poprawnego identyfikatora uzytkownika w tokenie");
    }

    public static string GetUserName(this ClaimsPrincipal user)
        =>
        user.FindFirstValue(ClaimTypes.Name) ?? user.FindFirstValue("unique_name")
            ?? throw new InvalidOperationException("Brak nazwy uzytkownika w tokenie");
}
