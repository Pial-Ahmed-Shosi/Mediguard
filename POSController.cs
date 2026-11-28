using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MediGuard.Data;
using MediGuard.Exceptions;
using MediGuard.Models;
using MediGuard.Models.ViewModels;
using MediGuard.Services;

namespace MediGuard.Controllers
{
    /// <summary>
    /// Simplified walk-in POS counter. Every action is restricted to the store Manager
    /// role; other staff (and customers) are redirected to the access-denied page.
    /// </summary>
    [Authorize(Roles = "Pharmacy Manager,Manager")]
    public class POSController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IPOSService _pos;
        private readonly ILogger<POSController> _logger;

        public POSController(
            ApplicationDbContext context,
            UserManager<ApplicationUser> userManager,
            IPOSService pos,
            ILogger<POSController> logger)
        {
            _context = context;
            _userManager = userManager;
            _pos = pos;
            _logger = logger;
        }

        // GET: /POS — the counter UI (search + catalog on the left, cart + payment on the right)
        [HttpGet]
        public IActionResult Index()
        {
            return View();
        }

        // GET: /POS/SearchMedicines?term={query} — live product grid data for the counter.
        // Matches barcode (exact, for scanners) or brand/generic name (contains).
        [HttpGet]
        public async Task<IActionResult> SearchMedicines(string? term = null)
        {
            var pharmacyId = await GetCurrentPharmacyIdAsync();
            if (pharmacyId == null)
            {
                return Json(new List<POSProductViewModel>());
            }

            var today = DateTime.UtcNow.Date;
            var query = _context.Medicines
                .AsNoTracking()
                .Where(m => m.PharmacyId == pharmacyId.Value && m.IsActive);

            if (!string.IsNullOrWhiteSpace(term))
            {
                var needle = term.Trim();
                query = query.Where(m =>
                    m.Barcode == needle ||
                    EF.Functions.ILike(m.BrandName, $"%{needle}%") ||
                    EF.Functions.ILike(m.GenericName, $"%{needle}%"));
            }

            var results = await query
                .OrderBy(m => m.BrandName)
                .Take(24)
                .Select(m => new POSProductViewModel
                {
                    MedicineId = m.Id,
                    BrandName = m.BrandName,
                    GenericName = m.GenericName,
                    Unit = m.Unit,
                    Barcode = m.Barcode,
                    UnitPrice = m.Price,
                    RequiresPrescription = m.RequiresPrescription,
                    AvailableStock = _context.Batches
                        .Where(b => b.PharmacyId == m.PharmacyId
                                    && b.MedicineId == m.Id
                                    && b.Status == "ACTIVE"
                                    && b.Quantity > 0
                                    && b.ExpiryDate > today)
                        .Sum(b => b.Quantity)
                })
                .ToListAsync();

            return Json(results);
        }

        // POST: /POS/Checkout — AJAX end-of-sale. Returns { success, orderId } or 400 with details.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Checkout([FromBody] POSCheckoutViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(new
                {
                    success = false,
                    errors = ModelState.Values
                        .SelectMany(v => v.Errors)
                        .Select(e => e.ErrorMessage)
                        .Where(m => !string.IsNullOrWhiteSpace(m))
                        .Distinct()
                });
            }

            var userId = _userManager.GetUserId(User);
            if (string.IsNullOrEmpty(userId))
            {
                return StatusCode(401, new { success = false, message = "Your session has expired. Please sign in again." });
            }

            try
            {
                var order = await _pos.ProcessCheckoutAsync(model, userId);

                return Json(new { success = true, orderId = order.Id, orderNumber = order.OrderNumber });
            }
            catch (InsufficientStockException ex)
            {
                return BadRequest(new { success = false, message = ex.Message });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { success = false, message = ex.Message });
            }
            catch (DbUpdateException ex)
            {
                _logger.LogError(ex, "POS checkout failed while persisting the sale.");
                return BadRequest(new { success = false, message = "The sale could not be saved. No stock was deducted — please try again." });
            }
        }

        // GET: /POS/Receipt/{id} — printable summary for a completed POS order.
        [HttpGet]
        public async Task<IActionResult> Receipt(Guid id)
        {
            var pharmacyId = await GetCurrentPharmacyIdAsync();
            if (pharmacyId == null)
            {
                return NotFound();
            }

            var order = await _context.Orders
                .AsNoTracking()
                .Include(o => o.Pharmacy)
                .Include(o => o.User)
                .Include(o => o.OrderItems)
                    .ThenInclude(i => i.Medicine)
                .Include(o => o.OrderItems)
                    .ThenInclude(i => i.Batch)
                .FirstOrDefaultAsync(o => o.Id == id && o.PharmacyId == pharmacyId.Value);

            if (order == null)
            {
                return NotFound();
            }

            var model = new ReceiptViewModel
            {
                OrderId = order.Id,
                OrderType = order.OrderType,
                ReceiptNumber = order.OrderNumber,
                TransactionDate = order.CreatedAt.ToLocalTime(),
                CashierName = order.User?.FullName ?? (User.Identity?.Name ?? "Manager"),
                PaymentMethod = order.PaymentMethod,
                Subtotal = order.Subtotal,
                TaxAmount = order.Tax,
                DiscountAmount = order.Discount,
                GrandTotal = order.TotalAmount,
                PaidAmount = order.PaymentStatus == "PAID" ? order.TotalAmount : 0m,
                ChangeAmount = 0m
            };

            if (order.Pharmacy != null)
            {
                model.PharmacyName = order.Pharmacy.Name;
                model.PharmacyAddress = string.IsNullOrWhiteSpace(order.Pharmacy.Address)
                    ? $"{order.Pharmacy.City}, Medical District"
                    : $"{order.Pharmacy.Address}, {order.Pharmacy.City}";
                model.LicenseNumber = order.Pharmacy.LicenseNumber;
                model.TaxId = $"TX-{order.Pharmacy.LicenseNumber.Replace(" ", "").ToUpperInvariant()}";
            }

            model.Items = order.OrderItems
                .OrderBy(i => i.Medicine?.BrandName)
                .Select(i => new ReceiptItemViewModel
                {
                    ItemName = i.Medicine != null
                        ? $"{i.Medicine.BrandName} ({i.Medicine.Unit})"
                        : "Unknown item",
                    Quantity = i.Quantity,
                    UnitPrice = i.UnitPrice,
                    LineTotal = i.LineTotal > 0 ? i.LineTotal : i.TotalPrice,
                    BatchNumber = i.Batch?.BatchNumber
                })
                .ToList();

            return View(model);
        }

        private async Task<Guid?> GetCurrentPharmacyIdAsync()
        {
            var userId = _userManager.GetUserId(User);
            if (string.IsNullOrEmpty(userId))
            {
                return null;
            }

            return await _context.Users
                .AsNoTracking()
                .Where(u => u.Id == userId)
                .Select(u => u.PharmacyId)
                .FirstOrDefaultAsync();
        }
    }
}
