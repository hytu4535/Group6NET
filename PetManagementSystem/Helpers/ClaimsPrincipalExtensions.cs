using System.Security.Claims;
using PetManagementSystem.Models;
namespace PetManagementSystem.Helpers;

public static class ClaimsPrincipalExtensions
{
    public static int? GetUserId(this ClaimsPrincipal principal)
    {
        var value = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        return int.TryParse(value, out var id) ? id : null;
    }

    public static bool HasPermission(this ClaimsPrincipal principal, string permissionCode)
    {
        return principal.Identity?.IsAuthenticated == true && principal.Claims.Any(x =>
            x.Type == "permission" &&
            string.Equals(x.Value, permissionCode, StringComparison.OrdinalIgnoreCase));
    }
}
