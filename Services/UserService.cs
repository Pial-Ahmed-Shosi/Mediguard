using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MediGuard.Data;
using MediGuard.Models;
using MediGuard.Models.ViewModels;

namespace MediGuard.Services
{
    public class UserService : IUserService
    {
        private readonly ApplicationDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;

        // Roles a branch manager may create; Admin and Customer are platform-level accounts.
        private static readonly string[] CreateableRoles =
        {
            ApplicationRoles.Pharmacist, ApplicationRoles.Cashier, ApplicationRoles.Deliveryman
        };

        public UserService(ApplicationDbContext context, UserManager<ApplicationUser> userManager)
        {
            _context = context;
            _userManager = userManager;
        }

        public async Task<StaffPagedListViewModel> GetStaffListAsync(
            Guid? pharmacyId, string search, string roleFilter, string statusFilter, int page, int pageSize = 10)
        {
            page = page < 1 ? 1 : page;

            var query = _context.Users.AsNoTracking().AsQueryable();

            // Strict tenant isolation unless an admin browses platform-wide.
            if (pharmacyId.HasValue)
            {
                query = query.Where(u => u.PharmacyId == pharmacyId.Value);
            }

            var term = (search ?? "").Trim().ToLower();
            if (term.Length > 0)
            {
                query = query.Where(u =>
                    u.FullName.ToLower().Contains(term)
                    || (u.Email != null && u.Email.ToLower().Contains(term))
                    || (u.PhoneNumber != null && u.PhoneNumber.ToLower().Contains(term)));
            }

            var canonicalRole = ApplicationRoles.Normalize(roleFilter);
            if (canonicalRole != null)
            {
                string[] spellings = ApplicationRoles.SpellingsOf(canonicalRole).ToArray();
                query = query.Where(u => u.Role != null && spellings.Contains(u.Role));
            }

            if (string.Equals(statusFilter, "Active", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(u => u.IsActive);
            }
            else if (string.Equals(statusFilter, "Inactive", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(u => !u.IsActive);
            }

            int totalItems = await query.CountAsync();
            int totalPages = (int)Math.Ceiling(totalItems / (double)pageSize);

            var rows = await query
                .OrderBy(u => u.FullName)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(u => new StaffUserListItemViewModel
                {
                    Id = u.Id,
                    FullName = u.FullName,
                    Email = u.Email ?? string.Empty,
                    Role = u.Role ?? string.Empty,
                    Phone = u.PhoneNumber,
                    PharmacyId = u.PharmacyId ?? Guid.Empty,
                    PharmacyName = u.Pharmacy != null ? u.Pharmacy.Name : null,
                    IsActive = u.IsActive,
                    CreatedAt = u.CreatedAt
                })
                .ToListAsync();

            foreach (var row in rows)
            {
                row.Role = ApplicationRoles.Normalize(row.Role) ?? row.Role;
            }

            await AttachExplicitGrantsAsync(rows);

            return new StaffPagedListViewModel
            {
                Users = rows,
                CurrentPage = page,
                TotalPages = totalPages,
                TotalItems = totalItems,
                Search = search ?? string.Empty,
                RoleFilter = roleFilter ?? string.Empty,
                StatusFilter = statusFilter ?? string.Empty,
                IsPlatformScope = !pharmacyId.HasValue
            };
        }

        private async Task AttachExplicitGrantsAsync(List<StaffUserListItemViewModel> rows)
        {
            var userIds = new List<Guid>();
            foreach (var id in rows.Select(r => r.Id))
            {
                if (Guid.TryParse(id, out Guid parsed) && !userIds.Contains(parsed))
                {
                    userIds.Add(parsed);
                }
            }

            if (userIds.Count == 0)
            {
                return;
            }

            var grants = await _context.UserPermissions
                .AsNoTracking()
                .Where(up => userIds.Contains(up.UserId) && up.IsGranted)
                .Select(up => new { up.UserId, up.PermissionId })
                .ToListAsync();

            foreach (var row in rows)
            {
                if (Guid.TryParse(row.Id, out Guid rowId))
                {
                    row.AssignedPermissionIds = grants
                        .Where(g => g.UserId == rowId)
                        .Select(g => g.PermissionId)
                        .ToList();
                }
            }
        }

        public async Task<(bool Success, string Message, string? TempPassword)> CreateStaffAsync(Guid pharmacyId, CreateStaffViewModel model)
        {
            if (pharmacyId == Guid.Empty)
            {
                return (false, "No pharmacy branch is attached to your account.", null);
            }

            var role = ApplicationRoles.Normalize(model.Role);
            if (role == null || !CreateableRoles.Contains(role))
            {
                return (false, $"Invalid role. Allowed roles: {string.Join(", ", CreateableRoles)}.", null);
            }

            var email = (model.Email ?? "").Trim();
            if (await _userManager.FindByEmailAsync(email) != null)
            {
                return (false, "A user with this email address already exists.", null);
            }

            string tempPassword = GenerateTemporaryPassword();

            var user = new ApplicationUser
            {
                Id = Guid.NewGuid().ToString(),
                UserName = email,
                Email = email,
                FullName = (model.FullName ?? "").Trim(),
                PhoneNumber = string.IsNullOrWhiteSpace(model.Phone) ? null : model.Phone.Trim(),
                PharmacyId = pharmacyId,
                Role = role,
                IsActive = true,
                EmailConfirmed = true
            };

            var result = await _userManager.CreateAsync(user, tempPassword);
            if (!result.Succeeded)
            {
                string errors = string.Join(", ", result.Errors.Select(e => e.Description));
                return (false, $"Failed to create user: {errors}", null);
            }

            await _userManager.AddToRoleAsync(user, role);

            return (true, $"{user.FullName} can now sign in with this temporary password.", tempPassword);
        }

        public async Task<StaffPermissionsViewModel?> GetPermissionsAsync(Guid? pharmacyId, string userId)
        {
            var user = await FindScopedUserAsync(pharmacyId, userId);
            if (user == null)
            {
                return null;
            }

            var canonicalRoles = (await _userManager.GetRolesAsync(user))
                .Append(user.Role)
                .Select(ApplicationRoles.Normalize)
                .Where(r => !string.IsNullOrEmpty(r))
                .Select(r => r!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var effective = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (canonicalRoles.Contains(ApplicationRoles.Admin))
            {
                foreach (var code in PermissionCodes.All())
                {
                    effective.Add(code);
                }
            }
            else if (canonicalRoles.Count > 0)
            {
                var roleGrants = await _context.RolePermissions
                    .AsNoTracking()
                    .Include(rp => rp.Role)
                    .Include(rp => rp.Permission)
                    .Where(rp => canonicalRoles.Contains(rp.Role.Name))
                    .Select(rp => rp.Permission.Code)
                    .ToListAsync();

                foreach (var code in roleGrants)
                {
                    effective.Add(code);
                }
            }

            if (!Guid.TryParse(user.Id, out Guid userGuid))
            {
                return null;
            }

            var overrides = await _context.UserPermissions
                .AsNoTracking()
                .Include(up => up.Permission)
                .Where(up => up.UserId == userGuid)
                .Select(up => new { up.IsGranted, Code = up.Permission.Code })
                .ToListAsync();

            foreach (var overrideRow in overrides)
            {
                if (overrideRow.IsGranted)
                {
                    effective.Add(overrideRow.Code);
                }
                else
                {
                    effective.Remove(overrideRow.Code);
                }
            }

            bool isMediPlusActive = user.PharmacyId.HasValue
                && await _context.Pharmacies.AnyAsync(p => p.Id == user.PharmacyId.Value && p.IsMediPlusActive);

            return new StaffPermissionsViewModel
            {
                UserId = user.Id,
                Permissions = effective.OrderBy(code => code).ToList(),
                IsMediPlusActive = isMediPlusActive
            };
        }

        public async Task<(bool Success, string Message)> UpdatePermissionsAsync(
            Guid? pharmacyId, string userId, List<string> permissionCodes, List<string> revokedCodes)
        {
            var user = await FindScopedUserAsync(pharmacyId, userId);
            if (user == null)
            {
                return (false, "User not found or you do not have permission to modify this user.");
            }

            if (!Guid.TryParse(user.Id, out Guid userGuid))
            {
                return (false, "Invalid user ID format.");
            }

            permissionCodes ??= new List<string>();
            revokedCodes ??= new List<string>();

            var requested = permissionCodes
                .Concat(revokedCodes)
                .Where(code => !string.IsNullOrWhiteSpace(code))
                .Select(code => code.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (requested.Count == 0)
            {
                return (false, "No permission changes were submitted.");
            }

            var permissionRows = await _context.Permissions
                .Where(p => requested.Contains(p.Code))
                .ToListAsync();

            var unknown = requested
                .Where(code => !permissionRows.Any(p => string.Equals(p.Code, code, StringComparison.OrdinalIgnoreCase)))
                .ToList();

            if (unknown.Count > 0)
            {
                return (false, $"Unknown permission code: {unknown[0]}");
            }

            var grantedSet = new HashSet<string>(
                permissionCodes.Select(code => (code ?? "").Trim()), StringComparer.OrdinalIgnoreCase);

            var permissionIds = permissionRows.Select(p => p.Id).ToList();

            var existing = await _context.UserPermissions
                .Where(up => up.UserId == userGuid && permissionIds.Contains(up.PermissionId))
                .ToListAsync();

            _context.UserPermissions.RemoveRange(existing);

            var nextRows = permissionRows.Select(permission => new UserPermission
            {
                UserId = userGuid,
                PermissionId = permission.Id,
                IsGranted = grantedSet.Contains(permission.Code)
            }).ToList();

            await _context.UserPermissions.AddRangeAsync(nextRows);
            await _context.SaveChangesAsync();

            return (true, "User permissions updated successfully.");
        }

        private async Task<ApplicationUser?> FindScopedUserAsync(Guid? pharmacyId, string userId)
        {
            if (string.IsNullOrWhiteSpace(userId))
            {
                return null;
            }

            var normalized = userId.Trim();

            return pharmacyId.HasValue
                ? await _context.Users.Include(u => u.Pharmacy).FirstOrDefaultAsync(u => u.Id == normalized && u.PharmacyId == pharmacyId.Value)
                : await _context.Users.Include(u => u.Pharmacy).FirstOrDefaultAsync(u => u.Id == normalized);
        }

        private static string GenerateTemporaryPassword()
        {
            const string validChars = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ1234567890!@#$%^&*";
            using var rng = RandomNumberGenerator.Create();
            byte[] bytes = new byte[10];
            rng.GetBytes(bytes);

            char[] chars = new char[10];
            for (int i = 0; i < 10; i++)
            {
                chars[i] = validChars[bytes[i] % validChars.Length];
            }

            return "Mg1!" + new string(chars);
        }
    }
}
