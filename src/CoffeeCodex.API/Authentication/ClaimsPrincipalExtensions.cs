using System.Security.Claims;

namespace CoffeeCodex.API.Authentication;

internal static class ClaimsPrincipalExtensions
{
    public static string? GetSubject(this ClaimsPrincipal principal)
    {
        return principal.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? principal.FindFirstValue("sub");
    }
}
