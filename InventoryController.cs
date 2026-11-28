using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using MediGuard.Data;
using MediGuard.Extensions;
using MediGuard.Filters;
using MediGuard.Models;
using MediGuard.Models.ViewModels;
using MediGuard.Services;

namespace MediGuard.Controllers
{
    [Authorize]
    public class InventoryController : Controller
    {
        private const int ExpiryWarningDays = 60;

        private readonly IBatchService _batchService;
        private readonly ApplicationDbContext _context;

        public InventoryController(IBatchService batchService, ApplicationDbContext context)
        {
            _batchService = batchService;
            _context = context;
        }

        // GET: /Inventory?search=...&view=all|low|expiring|expired
        [HttpGet]
        [HasPermission("inventory.view")]
        public async Task<IActionResult> Index(string? search, string? view)
        {
            var pharmacyId = this.ResolvePharmacyId();
            if (pharmacyId == Guid.Empty)
            {
                TempData["ErrorMessage"] = "No pharmacy branch is linked to your account.";
                return RedirectToAction("Index", "Dashboard");
            }

            var term = (search ?? string.Empty).Trim();

            var batches = await _context.Batches
                .AsNoTracking()
                .Include(b => b.Medicine)
                .Where(b => b.PharmacyId == pharmacyId && b.Status != "DISPOSED" && b.Medicine != null)
                .Where(b => term == "" || b.BatchNumber.ToLower().Contains(term.ToLower())
                            || b.Medicine!.BrandName.ToLower().Contains(term.ToLower())
                            || b.Medicine!.GenericName.ToLower().Contains(term.ToLower()))
                .OrderBy(b => b.ExpiryDate)
                .Select(b => new
                {
                    b.Id,
                    b.MedicineId,
                    b.BatchNumber,
                    BrandName = b.Medicine!.BrandName,
                    GenericName = b.Medicine!.GenericName,
                    b.Medicine!.Unit,
                    b.RemainingQuantity,
                    b.Quantity,
                    b.LowStockThreshold,
                    b.SellingPrice,
                    b.ManufacturingDate,
                    b.ExpiryDate,
                    b.Status
                })
                .Take(500)
                .ToListAsync();

            var today = DateTime.Today;

            var rows = batches.Select(b =>
            {
                var daysToExpiry = (b.ExpiryDate.Date - today).Days;
                var remaining = b.RemainingQuantity > 0 ? b.RemainingQuantity : b.Quantity;
                var threshold = b.LowStockThreshold > 0 ? b.LowStockThreshold : 10;

                return new InventoryBatchRowViewModel
                {
                    BatchId = b.Id,
                    MedicineId = b.MedicineId,
                    BatchNumber = b.BatchNumber,
                    BrandName = b.BrandName,
                    GenericName = b.GenericName,
                    Unit = b.Unit,
                    RemainingQuantity = remaining,
                    LowStockThreshold = threshold,
                    SellingPrice = b.SellingPrice,
                    ManufacturingDate = b.ManufacturingDate,
                    ExpiryDate = b.ExpiryDate,
                    DaysToExpiry = daysToExpiry,
                    ExpiryStatus = daysToExpiry < 0
                        ? "EXPIRED"
                        : (daysToExpiry <= 30 ? "CRITICAL_30_DAYS" : (daysToExpiry <= ExpiryWarningDays ? "WARNING_60_DAYS" : "HEALTHY")),
                    IsLowStock = remaining <= threshold,
                    Status = b.Status
                };
            }).ToList();

            var activeRows = rows.Where(r => r.Status == "ACTIVE").ToList();
            var lowStockRows = activeRows.Where(r => r.IsLowStock).ToList();
            var expiringRows = activeRows
                .Where(r => r.DaysToExpiry >= 0 && r.DaysToExpiry <= ExpiryWarningDays)
                .ToList();
            var expiredRows = rows.Where(r => r.DaysToExpiry < 0 && r.Status != "DISPOSED").ToList();

            var requestedView = (view ?? string.Empty).Trim().ToLowerInvariant();
            var visibleRows = requestedView switch
            {
                "low" => lowStockRows,
                "expiring" => expiringRows,
                "expired" => expiredRows,
                _ => rows
            };

            return View(new InventoryIndexViewModel
            {
                SearchTerm = term,
                View = requestedView is "low" or "expiring" or "expired" ? requestedView : "all",
                Rows = visibleRows,
                ActiveBatchCount = activeRows.Count,
                TotalUnitsInStock = activeRows.Sum(r => r.RemainingQuantity),
                LowStockCount = lowStockRows.Count,
                ExpiringCount = expiringRows.Count,
                ExpiredCount = expiredRows.Count,
                StockValue = activeRows.Sum(r => r.RemainingQuantity * r.SellingPrice)
            });
        }

        // POST: /Inventory/Restock
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("inventory.adjust_batch")]
        public async Task<IActionResult> Restock([FromForm] RestockBatchViewModel model)
        {
            var pharmacyId = this.ResolvePharmacyId();

            if (pharmacyId == Guid.Empty)
            {
                return Json(new { success = false, message = "No pharmacy branch is linked to your account." });
            }

            if (model.AddQuantity <= 0)
            {
                return Json(new { success = false, message = "Enter a quantity greater than zero." });
            }

            var batchNumber = (model.BatchNumber ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(batchNumber))
            {
                return Json(new { success = false, message = "Batch number is required." });
            }

            var batch = await _context.Batches
                .FirstOrDefaultAsync(b => b.PharmacyId == pharmacyId
                                          && b.BatchNumber.ToLower() == batchNumber.ToLower());

            if (batch == null)
            {
                return Json(new { success = false, message = $"No batch numbered '{batchNumber}' exists in this branch." });
            }

            var currentRemaining = batch.RemainingQuantity > 0 ? batch.RemainingQuantity : batch.Quantity;
            batch.Quantity = currentRemaining + model.AddQuantity;
            batch.RemainingQuantity = batch.Quantity;

            if (model.SellingPrice.HasValue && model.SellingPrice.Value > 0)
            {
                batch.SellingPrice = model.SellingPrice.Value;
            }

            if (batch.Status == "EXPIRED" || batch.Status == "FROZEN")
            {
                batch.Status = "ACTIVE";
            }

            batch.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            return Json(new
            {
                success = true,
                message = $"Added {model.AddQuantity} units to batch '{batch.BatchNumber}'. New stock: {batch.RemainingQuantity}.",
                remainingQuantity = batch.RemainingQuantity
            });
        }

        // GET: /Inventory/CreateBatch
        [HttpGet]
        [HasPermission("inventory.add")]
        public async Task<IActionResult> CreateBatch()
        {
            var pharmacyId = this.ResolvePharmacyId();
            var model = new BatchEntryViewModel
            {
                MedicineList = await GetMedicineSelectListAsync(pharmacyId)
            };

            return View(model);
        }

        // POST: /Inventory/CreateBatch
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("inventory.add")]
        public async Task<IActionResult> CreateBatch(BatchEntryViewModel model)
        {
            var pharmacyId = this.ResolvePharmacyId();

            if (!ModelState.IsValid)
            {
                model.MedicineList = await GetMedicineSelectListAsync(pharmacyId);
                return View(model);
            }

            var (success, message, createdBatch) = await _batchService.CreateBatchAsync(model, pharmacyId);

            if (!success)
            {
                ModelState.AddModelError(string.Empty, message);
                model.MedicineList = await GetMedicineSelectListAsync(pharmacyId);
                return View(model);
            }

            TempData["SuccessMessage"] = $"Batch '{model.BatchNumber}' added successfully.";
            return RedirectToAction(nameof(CreateBatch));
        }

        // GET: /Inventory/GetBatchesByMedicine?medicineId=...
        [HttpGet]
        [HasPermission("inventory.view")]
        public async Task<IActionResult> GetBatchesByMedicine(Guid medicineId)
        {
            if (medicineId == Guid.Empty)
            {
                return BadRequest("Invalid Medicine ID.");
            }

            var pharmacyId = this.ResolvePharmacyId();
            var batches = await _batchService.GetActiveBatchesFEFOAsync(medicineId, pharmacyId);

            return Json(batches);
        }

        #region Helper Methods

        private async Task<IEnumerable<SelectListItem>> GetMedicineSelectListAsync(Guid pharmacyId)
        {
            if (pharmacyId == Guid.Empty)
            {
                return new List<SelectListItem>();
            }

            return await _context.Medicines
                .AsNoTracking()
                .Where(m => m.PharmacyId == pharmacyId && m.IsActive)
                .OrderBy(m => m.BrandName)
                .Select(m => new SelectListItem
                {
                    Value = m.Id.ToString(),
                    Text = m.BrandName
                })
                .ToListAsync();
        }

        #endregion
    }
}
