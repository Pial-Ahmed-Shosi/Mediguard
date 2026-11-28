using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MediGuard.Data;
using MediGuard.Models.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MediGuard.Controllers
{
    public class StorefrontController : Controller
    {
        private const int ResultLimit = 240;

        private readonly ApplicationDbContext _context;

        public StorefrontController(ApplicationDbContext context)
        {
            _context = context;
        }

        [HttpGet]
        public async Task<IActionResult> Index(
            string? search,
            string? pharmacy,
            string? location,
            string? category)
        {
            var medicineTerm = Trim(search);
            var pharmacyTerm = Trim(pharmacy);
            var locationTerm = Trim(location);
            var selectedCategory = Trim(category);

            var query = _context.StorefrontProducts
                .AsNoTracking()
                .Include(p => p.Category)
                .Include(p => p.Pharmacy)
                .Include(p => p.Medicine)
                .Where(p => p.IsActive && p.StockQuantity >= 0);

            if (medicineTerm != null)
            {
                var pattern = Pattern(medicineTerm);
                query = query.Where(p =>
                    EF.Functions.ILike(p.BrandName, pattern) ||
                    EF.Functions.ILike(p.GenericName, pattern));
            }

            if (pharmacyTerm != null)
            {
                var pattern = Pattern(pharmacyTerm);
                query = query.Where(p => p.Pharmacy != null && EF.Functions.ILike(p.Pharmacy.Name, pattern));
            }

            if (locationTerm != null)
            {
                var pattern = Pattern(locationTerm);
                query = query.Where(p => p.Pharmacy != null &&
                    (EF.Functions.ILike(p.Pharmacy.City, pattern) ||
                     EF.Functions.ILike(p.Pharmacy.Address, pattern)));
            }

            if (selectedCategory != null)
            {
                query = query.Where(p => p.Category != null && p.Category.Name == selectedCategory);
            }

            var products = await query
                .OrderBy(p => p.BrandName)
                .ThenBy(p => p.UnitPrice)
                .Take(ResultLimit)
                .ToListAsync();

            var categories = await _context.StorefrontProducts
                .AsNoTracking()
                .Where(p => p.IsActive && p.Category != null)
                .Select(p => p.Category!.Name)
                .Distinct()
                .OrderBy(name => name)
                .ToListAsync();

            var model = new StorefrontViewModel
            {
                Products = products,
                Categories = categories,
                SearchTerm = medicineTerm,
                PharmacyTerm = pharmacyTerm,
                LocationTerm = locationTerm,
                SelectedCategory = selectedCategory
            };

            return View(model);
        }

        private static string? Trim(string? value) =>
            string.IsNullOrWhiteSpace(value) ? null : value.Trim();

        // Case-insensitive substring match; wildcards typed by the user are escaped.
        private static string Pattern(string term) =>
            "%" + term.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
    }
}
