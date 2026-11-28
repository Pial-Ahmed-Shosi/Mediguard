using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MediGuard.Data;
using MediGuard.Models;
using MediGuard.Models.ViewModels;
using MediGuard.Services;

namespace MediGuard.Controllers
{
    [Authorize(Roles = "Pharmacy Manager,Manager,Pharmacist,Admin")]
    public class AuditController : Controller
    {
        private readonly IAuditLogService _auditLogService;
        private readonly ApplicationDbContext _context;

        public AuditController(
            IAuditLogService auditLogService,
            ApplicationDbContext context)
        {
            _auditLogService = auditLogService;
            _context = context;
        }

        private Guid GetCurrentTenantId()
        {
            if (HttpContext.Items["PharmacyId"] is Guid pharmacyId && pharmacyId != Guid.Empty)
            {
                return pharmacyId;
            }

            var claim = User.FindFirst("PharmacyId") ?? User.FindFirst(ClaimTypes.GroupSid);
            if (claim != null && Guid.TryParse(claim.Value, out var claimId) && claimId != Guid.Empty)
            {
                return claimId;
            }

            return Guid.Empty;
        }

        [HttpGet]
        public async Task<IActionResult> Index(
            DateTime? startDate,
            DateTime? endDate,
            string? userId,
            string? actionType)
        {
            var pharmacyId = GetCurrentTenantId();
            var isAdmin = User.IsInRole(ApplicationRoles.Admin);

            // Branch staff must belong to a branch. A platform administrator has none by
            // design and reviews the whole installation, so it is scoped to every tenant.
            if (pharmacyId == Guid.Empty && !isAdmin)
            {
                TempData["ErrorMessage"] =
                    "Your account is not linked to a branch, so there is no audit trail to show.";
                return RedirectToAction("Index", "Dashboard");
            }

            Guid? scope = pharmacyId == Guid.Empty ? null : pharmacyId;

            var model = new AuditLogPageViewModel
            {
                StartDate = startDate,
                EndDate = endDate,
                SelectedUserId = userId,
                SelectedAction = actionType,
                IsPlatformScope = !scope.HasValue
            };

            // Load audit entries scoped strictly to the current authenticated tenant,
            // or across all tenants for an administrator.
            var logs = await _auditLogService.GetAuditLogsAsync(
                scope, startDate, endDate, userId, actionType);

            model.Entries = logs.Select(l => new AuditLogEntryViewModel
            {
                Id = l.Id.ToString(),
                Timestamp = l.Timestamp,
                UserId = l.UserId ?? string.Empty,
                UserName = l.User?.FullName ?? (string.IsNullOrEmpty(l.UserId) ? "System" : l.UserId),
                UserRole = l.User?.Role ?? "User",
                ActionType = l.Action,
                EntityName = l.EntityName,
                IpAddress = l.IpAddress ?? "N/A",
                BranchName = l.Pharmacy?.Name,
                OldValuesJson = l.OldValuesJson,
                NewValuesJson = l.NewValuesJson
            }).ToList();

            // Load users for the filter options, tenant-scoped unless reviewing the platform.
            var userQuery = _context.Users.AsNoTracking();
            if (scope.HasValue)
            {
                var tenantId = scope.Value;
                userQuery = userQuery.Where(u => u.PharmacyId == tenantId);
            }

            model.Users = await userQuery
                .OrderBy(u => u.FullName)
                .Select(u => new AuditUserOptionViewModel
                {
                    UserId = u.Id,
                    DisplayName = string.IsNullOrEmpty(u.FullName) ? (u.UserName ?? u.Id) : $"{u.FullName} ({u.Role})"
                })
                .ToListAsync();

            return View(model);
        }
    }
}
