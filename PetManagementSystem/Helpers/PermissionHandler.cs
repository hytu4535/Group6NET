using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using PetManagementSystem.Data;
using PetManagementSystem.Models;
namespace PetManagementSystem.Helpers;

public class PermissionHandler(AppDbContext dbContext) : AuthorizationHandler<PermissionRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        var userId = context.User.GetUserId();
        if (!userId.HasValue)
        {
            return;
        }

        // Authorization claims are snapshotted when the cookie is issued. Read the
        // current role/permissions so role changes do not require a logout/login and
        // an old admin cookie cannot retain privileges after its database role changes.
        var user = await dbContext.Users
            .AsNoTracking()
            .Include(x => x.Role)
                .ThenInclude(x => x!.RolePermissions)
                    .ThenInclude(x => x.Permission)
            .FirstOrDefaultAsync(x => x.Id == userId.Value);

        if (user is null ||
            !string.Equals(user.Status, "active", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(user.Role?.Status, "active", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var roleName = user?.Role?.Name?.Trim();
        if (string.Equals(roleName, "admin", StringComparison.OrdinalIgnoreCase))
        {
            context.Succeed(requirement);
            return;
        }

        var hasPermission = user?.Role?.RolePermissions.Any(rolePermission =>
            rolePermission.Permission is { IsActive: true } permission &&
            string.Equals(permission.Code, requirement.PermissionCode, StringComparison.OrdinalIgnoreCase)) == true;

        if (hasPermission)
        {
            context.Succeed(requirement);
        }
    }
}
