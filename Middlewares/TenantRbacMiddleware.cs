using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MediGuard.Data;
using MediGuard.Models;

namespace MediGuard.Middlewares
{
    public class TenantRbacMiddleware
    {
        public const string PharmacyIdKey = "PharmacyId";
        public const string IsMediPlusActiveKey = "IsMediPlusActive";
        public const string UserPermissionsKey = "UserPermissions";
        public const string UserRoleKey = "UserRole";

        private readonly RequestDelegate _next;

        public TenantRbacMiddleware(RequestDelegate next)
        {
            _next = next;
        }

        public async Task InvokeAsync(
            HttpContext context,
            ApplicationDbContext dbContext,
            UserManager<ApplicationUser> userManager)
        {
            if (context.User.Identity?.IsAuthenticated == true)
            {
                var userIdStr = userManager.GetUserId(context.User);

                if (!string.IsNullOrEmpty(userIdStr) && Guid.TryParse(userIdStr, out Guid userGuid))
                {
                    var user = await dbContext.Users
                        .Include(u => u.Pharmacy)
                        .AsNoTracking()
                        .FirstOrDefaultAsync(u => u.Id == userIdStr);

                    if (user != null)
                    {
                        context.Items[PharmacyIdKey] = user.PharmacyId;
                        context.Items[IsMediPlusActiveKey] = user.Pharmacy?.IsMediPlusActive ?? false;

                        // Identity roles are authoritative; ApplicationUser.Role is kept as a
                        // fallback for accounts created before role assignment was wired up.
                        var identityRoles = await userManager.GetRolesAsync(user);
                        var canonicalRoles = identityRoles
                            .Append(user.Role)
                            .Select(ApplicationRoles.Normalize)
                            .Where(r => !string.IsNullOrEmpty(r))
                            .Select(r => r!)
                            .ToHashSet(StringComparer.OrdinalIgnoreCase);

                        context.Items[UserRoleKey] = ResolveDisplayRole(canonicalRoles, user.Role);
                        context.Items[UserPermissionsKey] = await BuildPermissionSetAsync(
                            dbContext, canonicalRoles, userGuid);
                    }
                }
            }

            await _next(context);
        }

        private static string ResolveDisplayRole(HashSet<string> canonicalRoles, string? storedRole)
        {
            foreach (var role in ApplicationRoles.All)
            {
                if (canonicalRoles.Contains(role))
                {
                    return role;
                }
            }

            return ApplicationRoles.Normalize(storedRole) ?? ApplicationRoles.Customer;
        }

        private static async Task<HashSet<string>> BuildPermissionSetAsync(
            ApplicationDbContext dbContext,
            HashSet<string> canonicalRoles,
            Guid userGuid)
        {
            var permissions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // Platform admins are unconditionally granted every permission code.
            if (canonicalRoles.Contains(ApplicationRoles.Admin))
            {
                foreach (var code in PermissionCodes.All())
                {
                    permissions.Add(code);
                }

                return permissions;
            }

            if (canonicalRoles.Count > 0)
            {
                var roleGrants = await dbContext.RolePermissions
                    .Include(rp => rp.Role)
                    .Include(rp => rp.Permission)
                    .AsNoTracking()
                    .Select(rp => new { RoleName = rp.Role.Name, Code = rp.Permission.Code })
                    .ToListAsync();

                foreach (var grant in roleGrants)
                {
                    var canonical = ApplicationRoles.Normalize(grant.RoleName);
                    if (canonical != null && canonicalRoles.Contains(canonical))
                    {
                        permissions.Add(grant.Code);
                    }
                }
            }

            var overrides = await dbContext.UserPermissions
                .Include(up => up.Permission)
                .AsNoTracking()
                .Where(up => up.UserId == userGuid)
                .Select(up => new { up.IsGranted, Code = up.Permission.Code })
                .ToListAsync();

            // A user-level row can add a permission the role does not grant, or revoke one
            // it does; the staff permission editor relies on both directions.
            foreach (var overrideRow in overrides)
            {
                if (overrideRow.IsGranted)
                {
                    permissions.Add(overrideRow.Code);
                }
                else
                {
                    permissions.Remove(overrideRow.Code);
                }
            }

            return permissions;
        }
    }
}
