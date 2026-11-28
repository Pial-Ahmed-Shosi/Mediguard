using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MediGuard.Data;
using MediGuard.Extensions;
using MediGuard.Filters;
using MediGuard.Models;
using MediGuard.Models.ViewModels;
using MediGuard.Services;

namespace MediGuard.Controllers
{
    /// <summary>
    /// Manager-facing Medi+ B2B onboarding: apply for B2B access, track its status,
    /// and manage the partner API key once an Admin activates the application.
    /// </summary>
    [Authorize(Roles = "Pharmacy Manager")]
    [HasPermission(PermissionCodes.B2BMediPlusAccess)]
    public class PharmacyController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly IApiKeyService _apiKeyService;

        public PharmacyController(ApplicationDbContext context, IApiKeyService apiKeyService)
        {
            _context = context;
            _apiKeyService = apiKeyService;
        }

        // GET: /Pharmacy/B2BSettings
        [HttpGet]
        public async Task<IActionResult> B2BSettings()
        {
            var pharmacyId = this.ResolvePharmacyId();
            if (pharmacyId == Guid.Empty)
            {
                TempData["ErrorMessage"] = "No pharmacy branch is linked to your account.";
                return RedirectToAction("Index", "Dashboard");
            }

            var pharmacy = await _context.Pharmacies.AsNoTracking().FirstOrDefaultAsync(p => p.Id == pharmacyId);
            if (pharmacy == null)
            {
                TempData["ErrorMessage"] = "Pharmacy profile not found.";
                return RedirectToAction("Index", "Dashboard");
            }

            var model = new B2BSettingsViewModel
            {
                PharmacyId = pharmacy.Id,
                PharmacyName = pharmacy.Name,
                B2BStatus = pharmacy.B2BStatus,
                IsB2BRequested = pharmacy.IsB2BRequested,
                IsB2BEnabled = pharmacy.IsB2BEnabled,
                BusinessRegistrationNumber = pharmacy.BusinessRegistrationNumber,
                LicenseNumber = pharmacy.LicenseNumber,
                WebhookUrl = pharmacy.WebhookUrl
            };

            // Only the prefix/metadata of the active key is recoverable.
            var activeKey = await _context.PharmacyApiKeys
                .AsNoTracking()
                .Where(k => k.PharmacyId == pharmacyId && k.IsActive)
                .OrderByDescending(k => k.CreatedAt)
                .FirstOrDefaultAsync();

            if (activeKey != null)
            {
                model.ActiveKeyPrefix = activeKey.KeyPrefix;
                model.ActiveKeyCreatedAt = activeKey.CreatedAt;
                model.ActiveKeyLastUsedAt = activeKey.LastUsedAt;
            }

            // The raw key is displayed exactly once, right after approval/regeneration.
            model.NewlyGeneratedRawKey = TempData["B2BRawKey"] as string;
            model.B2BNotice = TempData["B2BNotice"] as string;
            model.B2BError = TempData["B2BError"] as string;

            return View(model);
        }

        // POST: /Pharmacy/RequestB2B
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RequestB2B(B2BRequestFormViewModel form)
        {
            var pharmacyId = this.ResolvePharmacyId();
            if (pharmacyId == Guid.Empty)
            {
                TempData["ErrorMessage"] = "No pharmacy branch is linked to your account.";
                return RedirectToAction("Index", "Dashboard");
            }

            var pharmacy = await _context.Pharmacies.FirstOrDefaultAsync(p => p.Id == pharmacyId);
            if (pharmacy == null)
            {
                TempData["B2BError"] = "Pharmacy profile not found.";
                return RedirectToAction(nameof(B2BSettings));
            }

            if (pharmacy.B2BStatus is "PENDING" or "ACTIVE")
            {
                TempData["B2BError"] = $"B2B access is already {pharmacy.B2BStatus.ToLowerInvariant()}; no new application is needed.";
                return RedirectToAction(nameof(B2BSettings));
            }

            if (!ModelState.IsValid)
            {
                TempData["B2BError"] = string.Join(" ", ModelState.Values
                    .SelectMany(v => v.Errors)
                    .Select(e => e.ErrorMessage));
                return RedirectToAction(nameof(B2BSettings));
            }

            pharmacy.IsB2BRequested = true;
            pharmacy.B2BRequestedAt = DateTime.UtcNow;
            pharmacy.B2BStatus = "PENDING";
            pharmacy.BusinessRegistrationNumber = form.BusinessRegistrationNumber.Trim();
            pharmacy.WebhookUrl = string.IsNullOrWhiteSpace(form.WebhookUrl) ? null : form.WebhookUrl.Trim();

            // Keep the branch license column in sync with what was submitted for review.
            if (string.IsNullOrWhiteSpace(pharmacy.LicenseNumber))
            {
                pharmacy.LicenseNumber = form.LicenseNumber.Trim();
            }

            await _context.SaveChangesAsync();

            TempData["B2BNotice"] = "B2B access request submitted. An platform admin will review the application.";
            return RedirectToAction(nameof(B2BSettings));
        }

        // POST: /Pharmacy/RegenerateB2BKey
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RegenerateB2BKey()
        {
            var pharmacy = await GetActiveB2BPharmacyAsync();
            if (pharmacy == null)
            {
                TempData["B2BError"] = "An approved, active B2B connection is required before a key can be generated.";
                return RedirectToAction(nameof(B2BSettings));
            }

            var (rawKey, _) = await _apiKeyService.GenerateApiKeyAsync(pharmacy.Id);
            TempData["B2BRawKey"] = rawKey;
            TempData["B2BNotice"] = "A new API key was generated. The old key has been deactivated.";
            return RedirectToAction(nameof(B2BSettings));
        }

        // POST: /Pharmacy/RevokeB2BKey
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RevokeB2BKey()
        {
            var pharmacy = await GetActiveB2BPharmacyAsync();
            if (pharmacy == null)
            {
                TempData["B2BError"] = "No active B2B connection found for your pharmacy.";
                return RedirectToAction(nameof(B2BSettings));
            }

            await _apiKeyService.RevokeKeyAsync(pharmacy.Id);
            TempData["B2BNotice"] = "The B2B API key has been revoked. Integrations using it will stop working immediately.";
            return RedirectToAction(nameof(B2BSettings));
        }

        private async Task<Pharmacy?> GetActiveB2BPharmacyAsync()
        {
            var pharmacyId = this.ResolvePharmacyId();
            if (pharmacyId == Guid.Empty)
            {
                return null;
            }

            return await _context.Pharmacies.FirstOrDefaultAsync(p =>
                p.Id == pharmacyId && p.IsB2BEnabled && p.B2BStatus == "ACTIVE");
        }
    }
}
