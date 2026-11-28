using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using MediGuard.Data;
using MediGuard.Models;

namespace MediGuard.Services
{
    /// <summary>
    /// Keeps the public customer storefront (StorefrontProduct listings) in sync with the
    /// per-pharmacy medicine catalog. Listings are what the storefront shows and what the
    /// cart / checkout / order flow reference by StorefrontProduct.Id, so every active medicine
    /// needs a listing to be visible to customers. Previously listings were only generated for
    /// the seeded demo pharmacy, which hid every other pharmacy's medicines.
    /// </summary>
    public static class StorefrontCatalogSync
    {
        /// <summary>
        /// Create or refresh the storefront listing for a single medicine. Does not call
        /// SaveChanges so callers can batch it with their own writes.
        /// </summary>
        public static async Task EnsureListingForMedicineAsync(ApplicationDbContext context, Medicine medicine)
        {
            var listing = await context.StorefrontProducts
                .FirstOrDefaultAsync(p => p.MedicineId == medicine.Id);

            if (listing == null)
            {
                listing = new StorefrontProduct
                {
                    MedicineId = medicine.Id,
                    PharmacyId = medicine.PharmacyId
                };
                context.StorefrontProducts.Add(listing);
            }

            var stock = await context.Batches
                .Where(b => b.MedicineId == medicine.Id && b.Status == "ACTIVE")
                .SumAsync(b => (int?)b.Quantity) ?? 0;

            listing.PharmacyId = medicine.PharmacyId;
            listing.CategoryId = medicine.CategoryId;
            listing.BrandName = medicine.BrandName;
            listing.GenericName = medicine.GenericName;
            listing.ImageUrl = medicine.ImageUrl;
            listing.UnitPrice = medicine.Price;
            listing.StockQuantity = stock;
            listing.RequiresPrescription = medicine.RequiresPrescription;
            listing.IsActive = medicine.IsActive;
        }

        /// <summary>
        /// Backfill storefront listings for every active medicine that does not already have one,
        /// across all pharmacies. Idempotent: safe to run on every startup. Returns the number of
        /// medicines that were newly surfaced.
        /// </summary>
        public static async Task<int> EnsureAllListingsAsync(ApplicationDbContext context)
        {
            var missing = await context.Medicines
                .Where(m => m.IsActive && !context.StorefrontProducts.Any(p => p.MedicineId == m.Id))
                .ToListAsync();

            foreach (var medicine in missing)
            {
                await EnsureListingForMedicineAsync(context, medicine);
            }

            if (missing.Count > 0)
            {
                await context.SaveChangesAsync();
            }

            return missing.Count;
        }
    }
}
