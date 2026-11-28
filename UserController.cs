using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MediGuard.Extensions;
using MediGuard.Filters;
using MediGuard.Middlewares;
using MediGuard.Models;
using MediGuard.Models.ViewModels;
using MediGuard.Services;

namespace MediGuard.Controllers
{
    /// <summary>
    /// Staff directory. Branch managers see their own team; platform admins see every branch.
    /// </summary>
    [Authorize]
    public class UserController : Controller
    {
        private readonly IUserService _userService;

        public UserController(IUserService userService)
        {
            _userService = userService;
        }

        //  Staff List Page (Initial Load)
        [HttpGet]
        [HasPermission("staff.view")]
        public async Task<IActionResult> Index()
        {
            if (!TryGetTenantScope(out Guid? scope))
            {
                return Forbid();
            }

            var model = await _userService.GetStaffListAsync(scope, search: "", roleFilter: "", statusFilter: "", page: 1);
            return View(model);
        }

        //  Fetch Staff Table (AJAX search & filter)
        [HttpGet]
        [HasPermission("staff.view")]
        public async Task<IActionResult> GetStaffList(string search = "", string roleFilter = "", string statusFilter = "", int page = 1)
        {
            return await RenderStaffTableAsync(search, roleFilter, statusFilter, page);
        }

        //  Alias endpoint used by user-management.js for live search and filter tabs
        [HttpGet]
        [HasPermission("staff.view")]
        public async Task<IActionResult> GetFilteredUsers(string searchTerm = "", string role = "All", string status = "All", int page = 1)
        {
            return await RenderStaffTableAsync(searchTerm, role, status, page);
        }

        private async Task<IActionResult> RenderStaffTableAsync(string search, string roleFilter, string statusFilter, int page)
        {
            if (!TryGetTenantScope(out Guid? scope))
            {
                return Forbid();
            }

            if (string.Equals(roleFilter, "All", StringComparison.OrdinalIgnoreCase))
            {
                roleFilter = string.Empty;
            }

            var model = await _userService.GetStaffListAsync(scope, search, roleFilter, statusFilter, page);
            return PartialView("_UserListTable", model);
        }

        //  Create New Staff Account
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("staff.create")]
        public async Task<IActionResult> CreateStaff([FromForm] CreateStaffViewModel model)
        {
            if (model == null)
            {
                return BadRequest(new { success = false, message = "Invalid data provided." });
            }

            if (!ModelState.IsValid)
            {
                var errors = ModelState
                    .Where(kv => kv.Value is { Errors.Count: > 0 })
                    .SelectMany(kv => kv.Value!.Errors.Select(e =>
                        string.IsNullOrWhiteSpace(e.ErrorMessage) ? $"{kv.Key} is invalid." : e.ErrorMessage))
                    .ToList();

                return BadRequest(new
                {
                    success = false,
                    message = errors.Count > 0 ? string.Join(" ", errors) : "Invalid data provided."
                });
            }

            if (!TryGetTenantScope(out Guid? scope) || scope == null)
            {
                return BadRequest(new { success = false, message = "Staff accounts must be created inside a pharmacy branch." });
            }

            var (success, message, tempPassword) = await _userService.CreateStaffAsync(scope.Value, model);

            if (!success)
            {
                return BadRequest(new { success = false, message });
            }

            return Ok(new { success = true, message, tempPassword });
        }

        //  Current effective permissions for one staff member (feeds the assignment modal)
        [HttpGet]
        [HasPermission("staff.permissions")]
        public async Task<IActionResult> Permissions(string id)
        {
            if (!TryGetTenantScope(out Guid? scope))
            {
                return Forbid();
            }

            var data = await _userService.GetPermissionsAsync(scope, id);
            if (data == null)
            {
                return NotFound(new { success = false, message = "Staff member not found in your branch." });
            }

            return Json(new { success = true, data });
        }

        //  Update Staff Permissions
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("staff.permissions")]
        public async Task<IActionResult> UpdatePermissions([FromBody] UpdatePermissionsViewModel model)
        {
            if (!ModelState.IsValid || model == null)
            {
                return BadRequest(new { success = false, message = "Invalid permission update payload." });
            }

            if (!TryGetTenantScope(out Guid? scope))
            {
                return Forbid();
            }

            // Medi+ B2B access can only be handed out while the branch subscription is live.
            bool mediPlusRequested = model.Permissions
                .Contains(PermissionCodes.B2BMediPlusAccess, StringComparer.OrdinalIgnoreCase);

            if (mediPlusRequested && HttpContext.Items[TenantRbacMiddleware.IsMediPlusActiveKey] is not true)
            {
                return BadRequest(new { success = false, message = "Medi+ B2B access requires an active subscription for this branch." });
            }

            var (success, message) = await _userService.UpdatePermissionsAsync(
                scope, model.UserId, model.Permissions, model.RevokedPermissions);

            if (!success)
            {
                return BadRequest(new { success = false, message });
            }

            return Ok(new { success = true, message });
        }

        /// <summary>
        /// Branch id for tenant staff, null for a platform admin browsing all branches,
        /// and false for an account that belongs to neither.
        /// </summary>
        private bool TryGetTenantScope(out Guid? scope)
        {
            var pharmacyId = this.ResolvePharmacyId();
            if (pharmacyId != Guid.Empty)
            {
                scope = pharmacyId;
                return true;
            }

            var role = HttpContext.Items[TenantRbacMiddleware.UserRoleKey] as string;
            bool isPlatformAdmin = ApplicationRoles.Is(role, ApplicationRoles.Admin);
            scope = isPlatformAdmin ? null : Guid.Empty;
            return isPlatformAdmin;
        }
    }
}
