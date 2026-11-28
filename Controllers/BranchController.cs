using System;
using System.Threading.Tasks;
using MediGuard.Data;
using MediGuard.Extensions;
using MediGuard.Filters;
using MediGuard.Models;
using MediGuard.Models.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MediGuard.Controllers
{
    /// <summary>Trading hours for the signed-in account's own branch.</summary>
    [Authorize]
    public class BranchController : Controller
    {
        private readonly ApplicationDbContext _context;

        public BranchController(ApplicationDbContext context)
        {
            _context = context;
        }

        // GET: /Branch
        [HttpGet]
        [HasPermission(PermissionCodes.BranchOpenClose)]
        public async Task<IActionResult> Index()
        {
            var pharmacyId = this.ResolvePharmacyId();
            var pharmacy = pharmacyId == Guid.Empty
                ? null
                : await _context.Pharmacies.AsNoTracking().FirstOrDefaultAsync(p => p.Id == pharmacyId);

            if (pharmacy == null)
            {
                TempData["ErrorMessage"] = "No pharmacy branch is linked to your account.";
                return RedirectToAction("Index", "Dashboard");
            }

            return View(new BranchStateViewModel
            {
                PharmacyName = pharmacy.Name,
                PharmacyAddress = pharmacy.Address,
                City = pharmacy.City,
                IsOpen = pharmacy.IsOpen,
                ChangedAtUtc = pharmacy.OpenStatusChangedAt,
                CanToggle = true
            });
        }

        // POST: /Branch/ToggleOpen
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(PermissionCodes.BranchOpenClose)]
        public async Task<IActionResult> ToggleOpen([FromBody] ToggleBranchRequest request)
        {
            var pharmacyId = this.ResolvePharmacyId();
            if (pharmacyId == Guid.Empty)
            {
                return Json(new { success = false, message = "No pharmacy branch is linked to your account." });
            }

            var pharmacy = await _context.Pharmacies.FirstOrDefaultAsync(p => p.Id == pharmacyId);
            if (pharmacy == null)
            {
                return Json(new { success = false, message = "This branch no longer exists." });
            }

            var nextOpen = request?.IsOpen ?? !pharmacy.IsOpen;
            if (pharmacy.IsOpen == nextOpen)
            {
                return Json(new
                {
                    success = true,
                    isOpen = pharmacy.IsOpen,
                    message = nextOpen ? $"{pharmacy.Name} is already open." : $"{pharmacy.Name} is already closed."
                });
            }

            pharmacy.IsOpen = nextOpen;
            pharmacy.OpenStatusChangedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            return Json(new
            {
                success = true,
                isOpen = pharmacy.IsOpen,
                message = nextOpen
                    ? $"{pharmacy.Name} is open. Customers can place online orders again."
                    : $"{pharmacy.Name} is closed. New online orders are paused; the catalogue stays visible."
            });
        }
    }

    public class ToggleBranchRequest
    {
        public bool? IsOpen { get; set; }
    }
}
