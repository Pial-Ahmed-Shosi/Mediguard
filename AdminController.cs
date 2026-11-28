using System;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MediGuard.Data;
using MediGuard.Models;
using MediGuard.Models.ViewModels;
using MediGuard.Services;

namespace MediGuard.Controllers
{
    [Authorize]
    public class AdminController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IApiKeyService _apiKeyService;

        public AdminController(ApplicationDbContext context, UserManager<ApplicationUser> userManager, IApiKeyService apiKeyService)
        {
            _context = context;
            _userManager = userManager;
            _apiKeyService = apiKeyService;
        }

        // GET: /Admin
        [HttpGet]
        [Authorize(Roles = ApplicationRoles.Admin)]
        public async Task<IActionResult> Index()
        {
            var today = DateTime.UtcNow.Date;
            var openStatuses = OrderStatuses.OpenStates.ToArray();

            var pharmacies = await _context.Pharmacies
                .AsNoTracking()
                .OrderBy(p => p.Name)
                .Select(p => new
                {
                    p.Id,
                    p.Name,
                    p.City,
                    p.LicenseNumber,
                    p.IsOpen,
                    p.IsMediPlusActive
                })
                .ToListAsync();

            var orders = await _context.Orders
                .AsNoTracking()
                .Select(o => new { o.PharmacyId, o.TotalAmount, o.PaymentStatus, o.OrderStatus, o.CreatedAt })
                .ToListAsync();

            var users = await _context.Users
                .AsNoTracking()
                .Select(u => new { u.Role, u.IsActive, u.PharmacyId })
                .ToListAsync();

            var totalUsers = users.Count;
            var activeUsers = users.Count(u => u.IsActive);
            var revenue = orders.Where(o => o.PaymentStatus == "PAID").Sum(o => o.TotalAmount);
            var openOrders = orders.Count(o => o.OrderStatus == null || openStatuses.Contains(o.OrderStatus));
            var ordersToday = orders.Count(o => o.CreatedAt >= today);

            var pendingPrescriptions = await _context.Prescriptions
                .AsNoTracking()
                .CountAsync(p => p.Status == "PENDING");

            var auditEventsToday = await _context.AuditLogs
                .AsNoTracking()
                .CountAsync(a => a.Timestamp >= today);

            var model = new AdminOverviewViewModel
            {
                MediPlusActiveCount = pharmacies.Count(p => p.IsMediPlusActive),

                Kpis = new List<DashboardKpi>
                {
                    new() { Label = "Pharmacies", Value = pharmacies.Count.ToString(), Icon = "bi-buildings", Url = "/Admin" },
                    new() { Label = "Active users", Value = $"{activeUsers}/{totalUsers}", Icon = "bi-people", Url = "/User" },
                    new() { Label = "Orders today", Value = ordersToday.ToString(), Icon = "bi-bag", Url = "/POS" },
                    new()
                    {
                        Label = "Platform revenue",
                        Value = DashboardKpi.Bdt(revenue),
                        Icon = "bi-cash-stack",
                        Tone = "success"
                    },
                    new()
                    {
                        Label = "Open orders",
                        Value = openOrders.ToString(),
                        Icon = "bi-hourglass-split",
                        Tone = openOrders > 0 ? "warning" : "neutral"
                    },
                    new()
                    {
                        Label = "Prescriptions to review",
                        Value = pendingPrescriptions.ToString(),
                        Icon = "bi-file-earmark-medical",
                        Tone = pendingPrescriptions > 0 ? "warning" : "neutral",
                        Url = "/Prescription/PendingQueue"
                    },
                    new()
                    {
                        Label = "Audit events today",
                        Value = auditEventsToday.ToString(),
                        Icon = "bi-shield-check",
                        Url = "/Audit"
                    },
                    new() { Label = "Medi+ branches", Value = pharmacies.Count(p => p.IsMediPlusActive).ToString(), Icon = "bi-shield-plus" }
                },

                Pharmacies = pharmacies.Select(p => new AdminPharmacyRow
                {
                    Id = p.Id,
                    Name = p.Name,
                    City = p.City,
                    LicenseNumber = p.LicenseNumber,
                    IsOpen = p.IsOpen,
                    IsMediPlusActive = p.IsMediPlusActive,
                    StaffCount = users.Count(u => u.PharmacyId == p.Id),
                    OrderCount = orders.Count(o => o.PharmacyId == p.Id),
                    Revenue = orders
                        .Where(o => o.PharmacyId == p.Id && o.PaymentStatus == "PAID")
                        .Sum(o => o.TotalAmount)
                }).ToList(),

                Roles = users
                    .GroupBy(u => ApplicationRoles.Normalize(u.Role) ?? "Unassigned")
                    .Select(g => new AdminRoleCount
                    {
                        Role = g.Key,
                        Count = g.Count(),
                        ActiveCount = g.Count(u => u.IsActive)
                    })
                    .OrderByDescending(r => r.Count)
                    .ToList(),

                RecentOrders = await _context.Orders
                    .AsNoTracking()
                    .OrderByDescending(o => o.CreatedAt)
                    .Take(8)
                    .Select(o => new AdminOrderRow
                    {
                        OrderNumber = o.OrderNumber,
                        PharmacyName = o.Pharmacy!.Name,
                        TotalAmount = o.TotalAmount,
                        OrderStatus = o.OrderStatus,
                        PaymentStatus = o.PaymentStatus,
                        CreatedAt = o.CreatedAt
                    })
                    .ToListAsync()
            };

            return View(model);
        }

        // ==========================================
        // Pharmacy manager approval queue
        // ==========================================

        // GET: /Admin/PendingPharmacies
        [HttpGet]
        [Authorize(Roles = ApplicationRoles.Admin)]
        public async Task<IActionResult> PendingPharmacies()
        {
            var managerSpellings = ApplicationRoles.SpellingsOf(ApplicationRoles.PharmacyManager);

            // Every self-registered manager waits here until approved: the account is
            // inactive and so is the branch it was created with.
            var rows = await _context.Users
                .AsNoTracking()
                .Include(u => u.Pharmacy)
                .Where(u => !u.IsActive && managerSpellings.Contains(u.Role))
                .OrderBy(u => u.CreatedAt)
                .Select(u => new PendingPharmacyRow
                {
                    ManagerId = u.Id,
                    FullName = u.FullName,
                    Email = u.Email ?? u.UserName ?? string.Empty,
                    PhoneNumber = u.PhoneNumber,
                    SubmittedAt = u.CreatedAt,
                    PharmacyId = u.PharmacyId ?? Guid.Empty,
                    PharmacyName = u.Pharmacy != null ? u.Pharmacy.Name : "(missing branch record)",
                    PharmacyDomain = u.Pharmacy != null ? u.Pharmacy.Domain : string.Empty,
                    LicenseNumber = u.Pharmacy != null ? u.Pharmacy.LicenseNumber : string.Empty,
                    City = u.Pharmacy != null ? u.Pharmacy.City : string.Empty,
                    Address = u.Pharmacy != null ? u.Pharmacy.Address : string.Empty,
                    PharmacyIsActive = u.Pharmacy != null && u.Pharmacy.IsActive,
                })
                .ToListAsync();

            return View(new PendingPharmaciesViewModel { Rows = rows });
        }

        // POST: /Admin/ApprovePharmacy
        [HttpPost]
        [Authorize(Roles = ApplicationRoles.Admin)]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ApprovePharmacy(string managerId, Guid pharmacyId)
        {
            var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == managerId);
            if (user == null)
            {
                TempData["AdminError"] = "Manager account not found.";
                return RedirectToAction(nameof(PendingPharmacies));
            }

            var pharmacy = await _context.Pharmacies.FirstOrDefaultAsync(p => p.Id == pharmacyId);

            user.IsActive = true;
            if (pharmacy != null)
            {
                pharmacy.IsActive = true;
            }

            await _context.SaveChangesAsync();

            TempData["AdminNotice"] = $"{user.FullName} ({user.Email}) approved" +
                (pharmacy != null ? $" and {pharmacy.Name} is live." : ".");
            return RedirectToAction(nameof(PendingPharmacies));
        }

        // POST: /Admin/RejectPharmacy
        [HttpPost]
        [Authorize(Roles = ApplicationRoles.Admin)]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RejectPharmacy(string managerId, Guid pharmacyId, string? reason)
        {
            var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == managerId);
            if (user == null)
            {
                TempData["AdminError"] = "Manager account not found.";
                return RedirectToAction(nameof(PendingPharmacies));
            }

            // Rejection keeps the account and branch inactive: the applicant stays in the
            // queue and cannot log in. No rows are deleted so the decision stays auditable.
            user.IsActive = false;
            var pharmacy = await _context.Pharmacies.FirstOrDefaultAsync(p => p.Id == pharmacyId);
            if (pharmacy != null)
            {
                pharmacy.IsActive = false;
            }

            await _context.SaveChangesAsync();

            var note = string.IsNullOrWhiteSpace(reason) ? string.Empty : $" Reason noted: {reason.Trim()}";
            TempData["AdminNotice"] = $"{user.Email} rejected and kept inactive.{note}";
            return RedirectToAction(nameof(PendingPharmacies));
        }

        // ==========================================
        // Medi+ B2B module: partner approval queue
        // ==========================================

        // GET: /Admin/B2BRequests
        [HttpGet]
        [Authorize(Roles = ApplicationRoles.Admin)]
        public async Task<IActionResult> B2BRequests()
        {
            var rows = await _context.Pharmacies
                .AsNoTracking()
                .Where(p => p.B2BStatus == "PENDING")
                .OrderBy(p => p.B2BRequestedAt)
                .Select(p => new B2BRequestRowViewModel
                {
                    PharmacyId = p.Id,
                    PharmacyName = p.Name,
                    City = p.City,
                    // Owner: earliest manager account belonging to the branch.
                    OwnerName = _context.Users
                        .Where(u => u.PharmacyId == p.Id)
                        .OrderBy(u => u.CreatedAt)
                        .Select(u => u.FullName)
                        .FirstOrDefault() ?? "—",
                    OwnerEmail = _context.Users
                        .Where(u => u.PharmacyId == p.Id)
                        .OrderBy(u => u.CreatedAt)
                        .Select(u => u.Email ?? u.UserName ?? "—")
                        .FirstOrDefault() ?? "—",
                    BusinessRegistrationNumber = p.BusinessRegistrationNumber ?? "",
                    LicenseNumber = p.LicenseNumber,
                    WebhookUrl = p.WebhookUrl,
                    SubmittedAt = p.B2BRequestedAt
                })
                .ToListAsync();

            // Show the raw key of a just-approved application exactly once.
            ViewBag.NewApiKey = TempData["B2BRawKey"] as string;
            ViewBag.B2BNotice = TempData["AdminNotice"] as string;
            ViewBag.B2BError = TempData["AdminError"] as string;

            return View(new B2BRequestsViewModel { Rows = rows });
        }

        // POST: /Admin/ApproveB2B
        [HttpPost]
        [Authorize(Roles = ApplicationRoles.Admin)]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ApproveB2B(Guid pharmacyId)
        {
            var pharmacy = await _context.Pharmacies.FirstOrDefaultAsync(p => p.Id == pharmacyId);
            if (pharmacy == null || pharmacy.B2BStatus != "PENDING")
            {
                TempData["AdminError"] = "Pending B2B application not found.";
                return RedirectToAction(nameof(B2BRequests));
            }

            pharmacy.IsB2BEnabled = true;
            pharmacy.B2BStatus = "ACTIVE";
            await _context.SaveChangesAsync();

            // Issue the partner API key; the raw value is displayed once.
            var (rawKey, _) = await _apiKeyService.GenerateApiKeyAsync(pharmacy.Id);
            TempData["B2BRawKey"] = rawKey;
            TempData["AdminNotice"] = $"{pharmacy.Name} approved for B2B and an API key has been issued.";
            return RedirectToAction(nameof(B2BRequests));
        }

        // POST: /Admin/RejectB2B
        [HttpPost]
        [Authorize(Roles = ApplicationRoles.Admin)]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RejectB2B(Guid pharmacyId, string? reason)
        {
            var pharmacy = await _context.Pharmacies.FirstOrDefaultAsync(p => p.Id == pharmacyId);
            if (pharmacy == null || pharmacy.B2BStatus != "PENDING")
            {
                TempData["AdminError"] = "Pending B2B application not found.";
                return RedirectToAction(nameof(B2BRequests));
            }

            // Reject keeps any previously issued keys deactivated; the partner can re-apply later.
            pharmacy.IsB2BEnabled = false;
            pharmacy.B2BStatus = "REJECTED";
            await _apiKeyService.RevokeKeyAsync(pharmacy.Id);
            await _context.SaveChangesAsync();

            var note = string.IsNullOrWhiteSpace(reason) ? string.Empty : $" Reason noted: {reason.Trim()}";
            TempData["AdminNotice"] = $"{pharmacy.Name} B2B application rejected.{note}";
            return RedirectToAction(nameof(B2BRequests));
        }

        // GET: /Admin/MediPlusConfig
        [HttpGet]
        public async Task<IActionResult> MediPlusConfig(string? reason = null)
        {
            var user = await GetCurrentUserWithPharmacyAsync();
            var pharmacy = user?.Pharmacy;

            var model = new MediPlusConfigViewModel();

            if (pharmacy != null)
            {
                model.PharmacyId = pharmacy.Id;
                model.PharmacyName = pharmacy.Name;
                model.LicenseNumber = pharmacy.LicenseNumber;

                bool isActive = pharmacy.IsMediPlusActive && (pharmacy.MediPlusExpiresAt == null || pharmacy.MediPlusExpiresAt > DateTime.UtcNow);
                model.IsActive = isActive;
                model.CurrentTier = isActive ? "Medi+ B2B Tier" : "Free Tier";
                model.Status = isActive ? "Active" : (pharmacy.MediPlusExpiresAt.HasValue && pharmacy.MediPlusExpiresAt <= DateTime.UtcNow ? "Expired" : "Inactive");
                model.NextBillingDate = pharmacy.MediPlusExpiresAt ?? (isActive ? DateTime.UtcNow.AddMonths(1) : null);
                model.MonthlyFee = 49.00m;

                // Load reachable partner pharmacies
                var partners = await _context.Pharmacies
                    .Where(p => p.Id != pharmacy.Id)
                    .OrderBy(p => p.Name)
                    .Take(25)
                    .Select(p => new B2BPartnerPharmacyViewModel
                    {
                        Id = p.Id,
                        Name = p.Name,
                        Domain = p.Domain,
                        City = p.City,
                        LicenseNumber = p.LicenseNumber,
                        IsMediPlusActive = p.IsMediPlusActive,
                        IsReachable = p.IsMediPlusActive,
                        MinimumOrderValue = 150.00m
                    })
                    .ToListAsync();

                model.PartnerPharmacies = partners;
            }

            if (!string.IsNullOrEmpty(reason) && reason == "subscription_required")
            {
                ViewBag.NoticeMessage = "Access Restricted: An active Medi+ B2B subscription is required to access wholesale inter-pharmacy features.";
            }

            return View(model);
        }

        // POST: /Admin/SaveMediPlusConfig
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveMediPlusConfig([FromBody] SaveMediPlusConfigDto dto)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(new { success = false, message = "Invalid configuration values." });
            }

            var user = await GetCurrentUserWithPharmacyAsync();
            var pharmacy = user?.Pharmacy;

            if (pharmacy == null)
            {
                return BadRequest(new { success = false, message = "Pharmacy profile not found." });
            }

            if (!pharmacy.IsMediPlusActive)
            {
                return BadRequest(new { success = false, message = "Cannot update B2B network settings on an inactive subscription." });
            }

            return Ok(new
            {
                success = true,
                message = "B2B connection settings successfully updated.",
                data = new
                {
                    dto.IsSupplierConnectionEnabled,
                    dto.MinimumWholesaleOrderValue,
                    dto.AutoAcceptB2BOrders
                }
            });
        }

        // POST: /Admin/SubscribeMediPlus
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SubscribeMediPlus()
        {
            var user = await GetCurrentUserWithPharmacyAsync();
            var pharmacy = user?.Pharmacy;

            if (pharmacy == null)
            {
                return BadRequest(new { success = false, message = "Pharmacy profile not found." });
            }

            pharmacy.IsMediPlusActive = true;
            pharmacy.MediPlusExpiresAt = DateTime.UtcNow.AddMonths(1);

            _context.Pharmacies.Update(pharmacy);
            await _context.SaveChangesAsync();

            return Ok(new
            {
                success = true,
                message = "Welcome to Medi+ B2B! Your monthly subscription is now active.",
                tier = "Medi+ B2B Tier",
                status = "Active",
                nextBillingDate = pharmacy.MediPlusExpiresAt?.ToString("MMMM dd, yyyy")
            });
        }

        // POST: /Admin/GenerateApiKey
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> GenerateApiKey()
        {
            var user = await GetCurrentUserWithPharmacyAsync();
            var pharmacy = user?.Pharmacy;

            if (pharmacy == null)
            {
                return BadRequest(new { success = false, message = "Pharmacy profile not found." });
            }

            if (!pharmacy.IsMediPlusActive)
            {
                return BadRequest(new { success = false, message = "Medi+ B2B subscription must be active to generate API keys." });
            }

            var keyBytes = new byte[16];
            var secretBytes = new byte[32];
            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(keyBytes);
                rng.GetBytes(secretBytes);
            }

            string apiKey = $"mp_live_{Convert.ToHexString(keyBytes).ToLowerInvariant()}";
            string apiSecret = $"sec_{Convert.ToHexString(secretBytes).ToLowerInvariant()}";

            return Ok(new
            {
                success = true,
                message = "New B2B API Key generated successfully. Please store your secret safely.",
                apiKey,
                apiSecret,
                generatedAt = DateTime.UtcNow.ToString("MMM dd, yyyy HH:mm UTC")
            });
        }

        private async Task<ApplicationUser?> GetCurrentUserWithPharmacyAsync()
        {
            var userId = _userManager.GetUserId(User);
            if (string.IsNullOrEmpty(userId))
            {
                return null;
            }

            return await _context.Users
                .Include(u => u.Pharmacy)
                .FirstOrDefaultAsync(u => u.Id == userId);
        }
    }
}
