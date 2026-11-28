using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MediGuard.Models;

namespace MediGuard.Data
{
    /// <summary>
    /// Brings the three parallel role systems (Identity roles, the custom Roles table,
    /// and Role/Permission grants) to a known good state on startup. Idempotent, so it
    /// repairs databases created before these rows existed without requiring a migration.
    /// </summary>
    public static class RbacSeeder
    {
        public static async Task SeedAsync(
            ApplicationDbContext context,
            RoleManager<IdentityRole> roleManager,
            ILogger logger)
        {
            await EnsureIdentityRolesAsync(roleManager, logger);

            var rolesByName = await EnsureCustomRolesAsync(context, logger);
            var permissionsByCode = await EnsurePermissionsAsync(context, logger);
            await EnsureRolePermissionsAsync(context, rolesByName, permissionsByCode, logger);
        }

        private static async Task EnsureIdentityRolesAsync(RoleManager<IdentityRole> roleManager, ILogger logger)
        {
            foreach (var roleName in ApplicationRoles.All)
            {
                if (!await roleManager.RoleExistsAsync(roleName))
                {
                    var result = await roleManager.CreateAsync(new IdentityRole(roleName));
                    if (!result.Succeeded)
                    {
                        logger.LogWarning(
                            "Could not create Identity role {Role}: {Errors}",
                            roleName,
                            string.Join(", ", result.Errors.Select(e => e.Description)));
                        continue;
                    }

                    logger.LogInformation("Created Identity role {Role}", roleName);
                }
            }
        }

        private static async Task<Dictionary<string, Role>> EnsureCustomRolesAsync(
            ApplicationDbContext context,
            ILogger logger)
        {
            var roles = await context.CustomRoles.ToListAsync();
            var nextId = roles.Count == 0 ? 1 : roles.Max(r => r.Id) + 1;

            // Index existing rows by their canonical name so the legacy "Manager" row is
            // reused instead of duplicating it as "Pharmacy Manager".
            var byCanonical = new Dictionary<string, Role>(StringComparer.OrdinalIgnoreCase);

            foreach (var role in roles)
            {
                var canonical = ApplicationRoles.Normalize(role.Name);
                if (canonical != null && !byCanonical.ContainsKey(canonical))
                {
                    byCanonical[canonical] = role;
                }
            }

            foreach (var canonical in ApplicationRoles.All)
            {
                if (byCanonical.ContainsKey(canonical))
                {
                    continue;
                }

                var role = new Role { Id = nextId++, Name = canonical };
                context.CustomRoles.Add(role);
                byCanonical[canonical] = role;
                logger.LogInformation("Seeded custom role {Role}", canonical);
            }

            await context.SaveChangesAsync();

            return byCanonical;
        }

        private static async Task<Dictionary<string, Permission>> EnsurePermissionsAsync(
            ApplicationDbContext context,
            ILogger logger)
        {
            var permissions = await context.Permissions.ToListAsync();
            var byCode = permissions.ToDictionary(p => p.Code, StringComparer.OrdinalIgnoreCase);
            var nextId = permissions.Count == 0 ? 1 : permissions.Max(p => p.Id) + 1;

            foreach (var (category, codes) in PermissionCodes.ByCategory)
            {
                foreach (var code in codes)
                {
                    if (byCode.ContainsKey(code))
                    {
                        continue;
                    }

                    var permission = new Permission { Id = nextId++, Code = code, Category = category };
                    context.Permissions.Add(permission);
                    byCode[code] = permission;
                    logger.LogInformation("Seeded permission {Code}", code);
                }
            }

            await context.SaveChangesAsync();
            return byCode;
        }

        private static async Task EnsureRolePermissionsAsync(
            ApplicationDbContext context,
            Dictionary<string, Role> rolesByName,
            Dictionary<string, Permission> permissionsByCode,
            ILogger logger)
        {
            var existing = await context.RolePermissions.ToListAsync();
            var existingPairs = existing
                .Select(rp => (rp.RoleId, rp.PermissionId))
                .ToHashSet();

            var added = 0;

            foreach (var (roleName, codes) in RoleDefaults.Grants)
            {
                if (!rolesByName.TryGetValue(ApplicationRoles.Normalize(roleName)!, out var role))
                {
                    continue;
                }

                foreach (var code in codes)
                {
                    if (!permissionsByCode.TryGetValue(code, out var permission))
                    {
                        continue;
                    }

                    if (!existingPairs.Add((role.Id, permission.Id)))
                    {
                        continue;
                    }

                    context.RolePermissions.Add(new RolePermission
                    {
                        RoleId = role.Id,
                        PermissionId = permission.Id
                    });
                    added++;
                }
            }

            if (added > 0)
            {
                await context.SaveChangesAsync();
                logger.LogInformation("Seeded {Count} role-permission grants", added);
            }
        }
    }
}
