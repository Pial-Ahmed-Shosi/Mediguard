using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MediGuard.Data;
using MediGuard.Models;
using MediGuard.Models.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace MediGuard.Services
{
    public class CartService : ICartService
    {
        public const decimal DeliveryFee = 60.00m;
        public const decimal FreeDeliveryThreshold = 1000.00m;
        public const int MaxQuantityPerLine = 20;

        private readonly ApplicationDbContext _context;

        public CartService(ApplicationDbContext context)
        {
            _context = context;
        }

        public static decimal CalculateDeliveryFee(decimal subtotal) =>
            subtotal <= 0m || subtotal >= FreeDeliveryThreshold ? 0m : DeliveryFee;

        public async Task<CartViewModel> GetCartAsync(string userId)
        {
            var rows = await _context.CartItems
                .AsNoTracking()
                .Include(c => c.Product)
                    .ThenInclude(p => p!.Pharmacy)
                .Include(c => c.Product)
                    .ThenInclude(p => p!.Category)
                .Include(c => c.Product)
                    .ThenInclude(p => p!.Medicine)
                .Where(c => c.UserId == userId)
                .OrderBy(c => c.CreatedAt)
                .ToListAsync();

            var cart = new CartViewModel();
            if (rows.Count == 0)
            {
                return cart;
            }

            foreach (var row in rows)
            {
                var product = row.Product;
                if (product == null)
                {
                    continue;
                }

                cart.Lines.Add(new CartLineViewModel
                {
                    LineId = row.Id,
                    ProductId = product.Id,
                    MedicineId = product.MedicineId,
                    MedicineName = product.BrandName,
                    GenericName = product.GenericName,
                    CategoryName = product.Category?.Name,
                    ImageUrl = product.ImageUrl ?? product.Medicine?.ImageUrl,
                    PharmacyName = product.Pharmacy?.Name,
                    UnitPrice = product.UnitPrice,
                    Quantity = row.Quantity,
                    AvailableStock = product.StockQuantity,
                    LineTotal = Math.Round(product.UnitPrice * row.Quantity, 2),
                    RequiresPrescription = product.RequiresPrescription
                });
            }

            var firstPharmacy = rows
                .Select(r => r.Product?.Pharmacy)
                .FirstOrDefault(p => p != null);

            cart.PharmacyId = firstPharmacy?.Id;
            cart.PharmacyName = firstPharmacy?.Name;
            cart.PharmacyAddress = firstPharmacy == null
                ? null
                : $"{firstPharmacy.Address}, {firstPharmacy.City}";
            cart.Subtotal = Math.Round(cart.Lines.Sum(l => l.LineTotal), 2);
            cart.DeliveryFee = CalculateDeliveryFee(cart.Subtotal);

            return cart;
        }

        public async Task<CartOperationResult> AddAsync(string userId, Guid productId, int quantity)
        {
            if (quantity <= 0)
            {
                quantity = 1;
            }

            var product = await _context.StorefrontProducts
                .FirstOrDefaultAsync(p => p.Id == productId && p.IsActive);

            if (product == null)
            {
                return await FailAsync(userId, "This item is no longer listed by any pharmacy.");
            }

            if (product.StockQuantity <= 0)
            {
                return await FailAsync(userId, $"{product.BrandName} is out of stock right now.");
            }

            var existing = await _context.CartItems
                .Include(c => c.Product)
                .Where(c => c.UserId == userId)
                .ToListAsync();

            var otherPharmacy = existing
                .Where(c => c.Product != null && c.Product.PharmacyId != product.PharmacyId)
                .Select(c => c.Product!.Pharmacy != null ? c.Product.Pharmacy.Name : null)
                .FirstOrDefault(n => !string.IsNullOrWhiteSpace(n));

            if (otherPharmacy != null)
            {
                return await FailAsync(userId,
                    $"Your cart still has items from {otherPharmacy}. Empty it before ordering from another pharmacy.");
            }

            var line = existing.FirstOrDefault(c => c.StorefrontProductId == productId);
            var wanted = (line?.Quantity ?? 0) + quantity;

            if (wanted > MaxQuantityPerLine)
            {
                return await FailAsync(userId, $"You can order up to {MaxQuantityPerLine} units of one item.");
            }

            if (wanted > product.StockQuantity)
            {
                return await FailAsync(userId,
                    $"Only {product.StockQuantity} unit(s) of {product.BrandName} are in stock.");
            }

            if (line == null)
            {
                _context.CartItems.Add(new CartLine
                {
                    UserId = userId,
                    StorefrontProductId = productId,
                    Quantity = wanted,
                    CreatedAt = DateTime.UtcNow
                });
            }
            else
            {
                line.Quantity = wanted;
                line.UpdatedAt = DateTime.UtcNow;
            }

            await _context.SaveChangesAsync();
            return await ResultAsync(userId, $"{product.BrandName} added to your cart.");
        }

        public async Task<CartOperationResult> SetQuantityAsync(string userId, Guid lineId, int quantity)
        {
            var line = await _context.CartItems
                .Include(c => c.Product)
                .FirstOrDefaultAsync(c => c.Id == lineId && c.UserId == userId);

            if (line == null)
            {
                return await FailAsync(userId, "That cart item could not be found.");
            }

            if (quantity <= 0)
            {
                _context.CartItems.Remove(line);
                await _context.SaveChangesAsync();
                return await ResultAsync(userId, "Item removed from your cart.");
            }

            var stock = line.Product?.StockQuantity ?? 0;
            if (quantity > MaxQuantityPerLine)
            {
                return await FailAsync(userId, $"You can order up to {MaxQuantityPerLine} units of one item.");
            }

            if (quantity > stock)
            {
                return await FailAsync(userId, $"Only {stock} unit(s) are in stock.");
            }

            line.Quantity = quantity;
            line.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            return await ResultAsync(userId, "Cart updated.");
        }

        public async Task<CartOperationResult> RemoveAsync(string userId, Guid lineId)
        {
            var line = await _context.CartItems
                .FirstOrDefaultAsync(c => c.Id == lineId && c.UserId == userId);

            if (line == null)
            {
                return await FailAsync(userId, "That cart item could not be found.");
            }

            _context.CartItems.Remove(line);
            await _context.SaveChangesAsync();

            return await ResultAsync(userId, "Item removed from your cart.");
        }

        public async Task<CartOperationResult> ClearAsync(string userId)
        {
            var lines = await _context.CartItems.Where(c => c.UserId == userId).ToListAsync();
            _context.CartItems.RemoveRange(lines);
            await _context.SaveChangesAsync();

            return await ResultAsync(userId, "Your cart is empty.");
        }

        public async Task<int> GetItemCountAsync(string userId)
        {
            return await _context.CartItems
                .Where(c => c.UserId == userId)
                .SumAsync(c => c.Quantity);
        }

        private async Task<CartOperationResult> ResultAsync(string userId, string message)
        {
            var cart = await GetCartAsync(userId);

            return new CartOperationResult
            {
                Success = true,
                Message = message,
                ItemCount = cart.ItemCount,
                Subtotal = cart.Subtotal,
                DeliveryFee = cart.DeliveryFee,
                Total = cart.Total
            };
        }

        private async Task<CartOperationResult> FailAsync(string userId, string message)
        {
            var cart = await GetCartAsync(userId);

            return new CartOperationResult
            {
                Success = false,
                Message = message,
                ItemCount = cart.ItemCount,
                Subtotal = cart.Subtotal,
                DeliveryFee = cart.DeliveryFee,
                Total = cart.Total
            };
        }
    }
}
