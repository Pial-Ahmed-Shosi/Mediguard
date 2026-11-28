using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MediGuard.Data;
using MediGuard.Extensions;
using MediGuard.Filters;
using MediGuard.Models.ViewModels;
using MediGuard.Services;

namespace MediGuard.Controllers
{
    [Authorize(Roles = "Pharmacy Manager,Admin")]
    [RequiresMediPlus]
    public class MediPlusB2BController : Controller
    {
        private readonly IMediPlusB2BService _b2bService;
        private readonly ApplicationDbContext _context;

        public MediPlusB2BController(IMediPlusB2BService b2bService, ApplicationDbContext context)
        {
            _b2bService = b2bService;
            _context = context;
        }

        // GET: /MediPlusB2B/Create
        [HttpGet]
        public async Task<IActionResult> Create()
        {
            var pharmacyId = this.ResolvePharmacyId();
            if (pharmacyId == Guid.Empty)
            {
                TempData["ErrorMessage"] = "No pharmacy branch is linked to your account.";
                return RedirectToAction("Index", "Dashboard");
            }

            var purchaser = await _context.Pharmacies
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == pharmacyId);

            var items = await _context.Batches
                .AsNoTracking()
                .Include(b => b.Medicine)
                .Include(b => b.Pharmacy)
                .Where(b => b.Pharmacy != null && b.Medicine != null
                            && b.Pharmacy.IsMediPlusActive
                            && b.PharmacyId != pharmacyId
                            && b.Status == "ACTIVE"
                            && b.RemainingQuantity > 0
                            && b.ExpiryDate > DateTime.UtcNow
                            && b.Medicine.IsActive)
                .OrderBy(b => b.ExpiryDate)
                .Select(b => new PartnerBatchViewModel
                {
                    MedicineId = b.MedicineId,
                    BatchId = b.Id,
                    BrandName = b.Medicine!.BrandName,
                    GenericName = b.Medicine!.GenericName,
                    Unit = b.Medicine!.Unit,
                    BatchNumber = b.BatchNumber,
                    AvailableQuantity = b.RemainingQuantity,
                    UnitPrice = b.SellingPrice,
                    ExpiryDate = b.ExpiryDate,
                    SupplierPharmacyId = b.PharmacyId,
                    SupplierPharmacyName = b.Pharmacy!.Name,
                    City = b.Pharmacy!.City
                })
                .Take(200)
                .ToListAsync();

            return View(new MediPlusB2BCatalogViewModel
            {
                PurchaserPharmacyId = pharmacyId,
                PurchaserPharmacyName = purchaser?.Name ?? "Your pharmacy",
                Items = items
            });
        }

        // POST: /MediPlusB2B/CreateB2BOrder
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateB2BOrder([FromBody] B2BOrderViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(new { success = false, message = "Invalid order data provided." });
            }

            // The browser is not trusted with the tenant id: overwrite it with the session value.
            model.PurchaserPharmacyId = this.ResolvePharmacyId();

            var (success, message, orderId) = await _b2bService.CreateB2BOrderAsync(model);

            if (!success)
            {
                return BadRequest(new { success = false, message });
            }

            return Json(new { success = true, message, orderId });
        }
    }
}
