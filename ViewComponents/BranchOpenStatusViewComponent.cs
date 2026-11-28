using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MediGuard.Data;
using MediGuard.Middlewares;
using MediGuard.Models;
using MediGuard.Models.ViewModels;

namespace MediGuard.ViewComponents
{
    /// <summary>
    /// Renders the branch trading state, plus the open/close switch for accounts
    /// holding branch.open_close. Emits nothing for accounts without a branch.
    /// </summary>
    public class BranchOpenStatusViewComponent : ViewComponent
    {
        private readonly ApplicationDbContext _context;

        public BranchOpenStatusViewComponent(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<IViewComponentResult> InvokeAsync()
        {
            var claimValue = UserClaimsPrincipal.FindFirst(TenantRbacMiddleware.PharmacyIdKey)?.Value;
            if (!Guid.TryParse(claimValue, out var pharmacyId) || pharmacyId == Guid.Empty)
            {
                return Content(string.Empty);
            }

            var pharmacy = await _context.Pharmacies
                .AsNoTracking()
                .Where(p => p.Id == pharmacyId)
                .Select(p => new BranchStateViewModel
                {
                    PharmacyName = p.Name,
                    PharmacyAddress = p.Address,
                    City = p.City,
                    IsOpen = p.IsOpen,
                    ChangedAtUtc = p.OpenStatusChangedAt
                })
                .FirstOrDefaultAsync();

            if (pharmacy == null)
            {
                return Content(string.Empty);
            }

            var permissions = HttpContext.Items[TenantRbacMiddleware.UserPermissionsKey] as HashSet<string>
                ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            pharmacy.CanToggle = permissions.Contains(PermissionCodes.BranchOpenClose);

            return View(pharmacy);
        }
    }
}
