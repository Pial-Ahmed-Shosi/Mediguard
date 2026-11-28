using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using MediGuard.Data;
using MediGuard.Extensions;
using MediGuard.Services;
using MediGuard.Models.ViewModels;
using MediGuard.Models.ViewModels.Medicine;

namespace MediGuard.Controllers
{
    [Authorize]
    public class MedicineController : Controller
    {
        private readonly IMedicineService _medicineService;
        private readonly ICategoryService _categoryService;
        private readonly IManufacturerService _manufacturerService;
        private readonly IMedicineImageStore _medicineImageStore;
        private readonly ApplicationDbContext _context;

        public MedicineController(
            IMedicineService medicineService,
            ICategoryService categoryService,
            IManufacturerService manufacturerService,
            IMedicineImageStore medicineImageStore,
            ApplicationDbContext context)
        {
            _medicineService = medicineService;
            _categoryService = categoryService;
            _manufacturerService = manufacturerService;
            _medicineImageStore = medicineImageStore;
            _context = context;
        }

        private Guid GetCurrentPharmacyId() => this.ResolvePharmacyId();

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var pharmacyId = GetCurrentPharmacyId();
            if (pharmacyId == Guid.Empty)
            {
                TempData["ErrorMessage"] = "Pharmacy context is missing.";
                return RedirectToAction("Index", "Home");
            }

            // Populate initial dropdowns dynamically from tenant-scoped data
            var categories = await _categoryService.GetCategoriesByPharmacyAsync(pharmacyId);
            var manufacturers = await _manufacturerService.GetManufacturersByPharmacyAsync(pharmacyId);

            var vm = new MedicineCatalogViewModel
            {
                Categories = categories.Select(c => new SelectListItem { Value = c.Id.ToString(), Text = c.Name }).ToList(),
                Manufacturers = manufacturers.Select(m => new SelectListItem { Value = m.Id.ToString(), Text = m.Name }).ToList()
            };

            return View(vm);
        }

        [HttpGet]
        public async Task<IActionResult> LoadMedicineTable(string? search, Guid? categoryId, Guid? manufacturerId, bool rxOnly)
        {
            var pharmacyId = GetCurrentPharmacyId();
            if (pharmacyId == Guid.Empty)
            {
                return BadRequest("Invalid pharmacy tenant context.");
            }

            var query = _context.Medicines
                .Include(m => m.Category)
                .Include(m => m.Manufacturer)
                .Where(m => m.PharmacyId == pharmacyId)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var lowerSearch = search.Trim().ToLower();
                query = query.Where(m => m.BrandName.ToLower().Contains(lowerSearch)
                                      || m.GenericName.ToLower().Contains(lowerSearch)
                                      || (m.Barcode != null && m.Barcode.ToLower().Contains(lowerSearch)));
            }

            if (categoryId.HasValue && categoryId.Value != Guid.Empty)
            {
                query = query.Where(m => m.CategoryId == categoryId);
            }

            if (manufacturerId.HasValue && manufacturerId.Value != Guid.Empty)
            {
                query = query.Where(m => m.ManufacturerId == manufacturerId);
            }

            if (rxOnly)
            {
                query = query.Where(m => m.IsRxOnly);
            }

            var medicines = await query.Select(m => new MedicineGridItemViewModel
            {
                Id = m.Id,
                BrandName = m.BrandName,
                GenericName = m.GenericName,
                Barcode = m.Barcode,
                CategoryName = m.Category != null ? m.Category.Name : "N/A",
                ManufacturerName = m.Manufacturer != null ? m.Manufacturer.Name : "N/A",
                Unit = m.Unit,
                Price = m.Price,
                IsRxOnly = m.IsRxOnly,
                RequiresPrescription = m.RequiresPrescription,
                ImageUrl = m.ImageUrl,
                TotalAvailableStock = _context.Batches
                    .Where(b => b.MedicineId == m.Id && b.PharmacyId == pharmacyId && b.Status == "ACTIVE")
                    .Sum(b => b.RemainingQuantity)
            }).ToListAsync();

            return PartialView("_MedicineTable", medicines);
        }

        [HttpGet]
        public async Task<IActionResult> Search(
            string? term,
            Guid? categoryId,
            bool? rxOnly,
            int page = 1,
            int pageSize = 10)
        {
            var pharmacyId = GetCurrentPharmacyId();
            if (pharmacyId == Guid.Empty)
            {
                return BadRequest(new { success = false, message = "Invalid pharmacy tenant context." });
            }

            var result = await _medicineService.SearchMedicinesAsync(
                pharmacyId,
                term,
                categoryId,
                rxOnly,
                page,
                pageSize);

            return Json(new
            {
                success = true,
                data = result.Medicines,
                currentPage = result.CurrentPage,
                totalPages = result.TotalPages,
                totalCount = result.TotalCount,
                pageSize = result.PageSize
            });
        }

        [HttpGet]
        public async Task<IActionResult> Details(Guid id)
        {
            var pharmacyId = GetCurrentPharmacyId();
            var medicine = await _medicineService.GetMedicineByIdAsync(id, pharmacyId);
            if (medicine == null)
            {
                return NotFound();
            }

            return View(medicine);
        }

        [HttpGet]
        public async Task<IActionResult> Create()
        {
            var pharmacyId = GetCurrentPharmacyId();
            await PopulateDropdownsAsync(pharmacyId);
            return View(new CreateMedicineViewModel());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(CreateMedicineViewModel model)
        {
            var pharmacyId = GetCurrentPharmacyId();

            if (!ModelState.IsValid)
            {
                await PopulateDropdownsAsync(pharmacyId);
                return View(model);
            }

            // Reject a bad image up front so the medicine is never created without it.
            string? imageError = ValidateImage(model.ImageFile);
            if (imageError != null)
            {
                ModelState.AddModelError(nameof(model.ImageFile), imageError);
                await PopulateDropdownsAsync(pharmacyId);
                return View(model);
            }

            var result = await _medicineService.CreateMedicineAsync(model, pharmacyId);
            if (!result.Success)
            {
                ModelState.AddModelError("Barcode", result.Message);
                await PopulateDropdownsAsync(pharmacyId);
                return View(model);
            }

            if (model.ImageFile is { Length: > 0 } && result.Id.HasValue)
            {
                string imageUrl = await _medicineImageStore.UploadAsync(model.ImageFile, result.Id.Value);
                var saved = await _context.Medicines.FindAsync(result.Id.Value);
                if (saved != null)
                {
                    saved.ImageUrl = imageUrl;
                    await _context.SaveChangesAsync();
                }
            }

            TempData["SuccessMessage"] = result.Message;
            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        public async Task<IActionResult> Edit(Guid id)
        {
            var pharmacyId = GetCurrentPharmacyId();
            var medicine = await _medicineService.GetMedicineByIdAsync(id, pharmacyId);
            if (medicine == null)
            {
                return NotFound();
            }

            var editModel = new EditMedicineViewModel
            {
                Id = medicine.Id,
                PharmacyId = medicine.PharmacyId,
                BrandName = medicine.BrandName,
                GenericName = medicine.GenericName,
                Barcode = medicine.Barcode,
                CategoryId = medicine.CategoryId ?? Guid.Empty,
                ManufacturerId = medicine.ManufacturerId ?? Guid.Empty,
                IsRxOnly = medicine.IsRxOnly,
                Unit = medicine.Unit,
                Price = medicine.Price,
                IsActive = medicine.IsActive,
                CurrentImageUrl = medicine.ImageUrl
            };

            await PopulateDropdownsAsync(pharmacyId, editModel.CategoryId, editModel.ManufacturerId);
            return View(editModel);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(EditMedicineViewModel model)
        {
            var pharmacyId = GetCurrentPharmacyId();

            if (!ModelState.IsValid)
            {
                model.CurrentImageUrl = (await _context.Medicines
                    .FirstOrDefaultAsync(m => m.Id == model.Id && m.PharmacyId == pharmacyId))?.ImageUrl;
                await PopulateDropdownsAsync(pharmacyId, model.CategoryId, model.ManufacturerId);
                return View(model);
            }

            string? imageError = ValidateImage(model.ImageFile);
            if (imageError != null)
            {
                ModelState.AddModelError(nameof(model.ImageFile), imageError);
                model.CurrentImageUrl = (await _context.Medicines
                    .FirstOrDefaultAsync(m => m.Id == model.Id && m.PharmacyId == pharmacyId))?.ImageUrl;
                await PopulateDropdownsAsync(pharmacyId, model.CategoryId, model.ManufacturerId);
                return View(model);
            }

            var result = await _medicineService.UpdateMedicineAsync(model, pharmacyId);
            if (!result.Success)
            {
                ModelState.AddModelError("Barcode", result.Message);
                await PopulateDropdownsAsync(pharmacyId, model.CategoryId, model.ManufacturerId);
                return View(model);
            }

            if (model.ImageFile is { Length: > 0 })
            {
                var saved = await _context.Medicines.FindAsync(model.Id);
                if (saved != null && saved.PharmacyId == pharmacyId)
                {
                    string imageUrl = await _medicineImageStore.UploadAsync(model.ImageFile, model.Id);
                    string? oldImageUrl = saved.ImageUrl;
                    saved.ImageUrl = imageUrl;
                    await _context.SaveChangesAsync();
                    await _medicineImageStore.DeleteAsync(oldImageUrl);
                }
            }

            TempData["SuccessMessage"] = result.Message;
            return RedirectToAction(nameof(Index));
        }

        /// <summary>Runs the shared upload rules against the optional image and returns a customer-facing reason, or null when acceptable.</summary>
        private static string? ValidateImage(Microsoft.AspNetCore.Http.IFormFile? file)
        {
            if (file == null || file.Length == 0)
            {
                return null;
            }

            try
            {
                PrescriptionUploadRules.Validate(
                    file,
                    PrescriptionUploadRules.MaxMedicineImageSizeBytes,
                    PrescriptionUploadRules.AllowedImageMimeTypes,
                    "medicine image");
                return null;
            }
            catch (ArgumentException ex)
            {
                return ex.Message;
            }
        }

        [HttpGet]
        public async Task<IActionResult> CheckBarcode(string barcode, Guid? excludeId)
        {
            var pharmacyId = GetCurrentPharmacyId();
            bool isUnique = await _medicineService.IsBarcodeUniqueAsync(barcode, pharmacyId, excludeId);
            return Json(new { isUnique });
        }

        private async Task PopulateDropdownsAsync(Guid pharmacyId, Guid? selectedCategory = null, Guid? selectedManufacturer = null)
        {
            var categories = await _categoryService.GetCategoriesByPharmacyAsync(pharmacyId);
            var manufacturers = await _manufacturerService.GetManufacturersByPharmacyAsync(pharmacyId);

            ViewBag.Categories = new SelectList(categories, "Id", "Name", selectedCategory);
            ViewBag.Manufacturers = new SelectList(manufacturers, "Id", "Name", selectedManufacturer);
        }
    }
}