using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MediGuard.Data;
using MediGuard.Exceptions;
using MediGuard.Models;
using MediGuard.Models.ViewModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MediGuard.Services
{
    /// <summary>
    /// Core business logic of the walk-in POS counter. One checkout turns the on-screen
    /// cart into a paid <see cref="Order"/>: prices are re-read from the database, stock is
    /// deducted FEFO (earliest expiry first) from the pharmacy's active inventory batches,
    /// order item lines are written per batch, and the payment is recorded against the ledger.
    /// Everything happens inside a single database transaction so a failed sale never
    /// leaves half-deducted stock behind.
    /// </summary>
    public class POSService : IPOSService
    {
        /// <summary>Flat sales tax applied to every walk-in POS sale, matching the receipt view.</summary>
        public const decimal TaxRate = 0.05m;

        private readonly ApplicationDbContext _context;
        private readonly IInventoryDeductionService _deduction;
        private readonly ILogger<POSService> _logger;

        public POSService(
            ApplicationDbContext context,
            IInventoryDeductionService deduction,
            ILogger<POSService> logger)
        {
            _context = context;
            _deduction = deduction;
            _logger = logger;
        }

        public async Task<Order> ProcessCheckoutAsync(POSCheckoutViewModel model, string managerUserId)
        {
            if (model?.Items == null || model.Items.Count == 0)
            {
                throw new InvalidOperationException("The cart is empty. Add at least one item before checking out.");
            }

            var paymentMethod = NormalisePaymentMethod(model.PaymentMethod);

            var manager = await _context.Users
                .Include(u => u.Pharmacy)
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == managerUserId)
                ?? throw new InvalidOperationException("The signed-in POS operator could not be found.");

            var pharmacyId = manager.PharmacyId
                ?? throw new InvalidOperationException("This account is not attached to a pharmacy branch, so it cannot sell over the counter.");

            // Merge repeated cart lines for the same medicine so stock checks and deductions
            // see one total quantity per product.
            var quantitiesByMedicine = model.Items
                .GroupBy(i => i.MedicineId)
                .Select(g => new { MedicineId = g.Key, Quantity = g.Sum(i => i.Quantity) })
                .ToList();

            if (quantitiesByMedicine.Any(q => q.Quantity <= 0))
            {
                throw new InvalidOperationException("Every cart line must sell at least one unit.");
            }

            var medicines = await _context.Medicines
                .AsNoTracking()
                .Where(m => m.PharmacyId == pharmacyId
                            && m.IsActive
                            && quantitiesByMedicine.Select(q => q.MedicineId).Contains(m.Id))
                .ToListAsync();

            var medicineById = medicines.ToDictionary(m => m.Id);

            foreach (var line in quantitiesByMedicine)
            {
                if (!medicineById.TryGetValue(line.MedicineId, out var medicine))
                {
                    throw new InvalidOperationException("One of the cart items is no longer available at this branch. Please search it again.");
                }

                // Fail fast with the product name before any batch is touched.
                var available = await _context.Batches
                    .AsNoTracking()
                    .Where(b => b.PharmacyId == pharmacyId
                                && b.MedicineId == medicine.Id
                                && b.Status == "ACTIVE"
                                && b.Quantity > 0
                                && b.ExpiryDate.Date > DateTime.UtcNow.Date)
                    .SumAsync(b => (int?)b.Quantity) ?? 0;

                if (available < line.Quantity)
                {
                    throw new InsufficientStockException(
                        $"Not enough stock for {medicine.BrandName}: requested {line.Quantity}, only {available} active unit(s) available.");
                }
            }

            decimal subtotal = 0m;
            foreach (var line in quantitiesByMedicine)
            {
                subtotal += Math.Round(medicineById[line.MedicineId].Price * line.Quantity, 2);
            }

            var tax = Math.Round(subtotal * TaxRate, 2);
            var now = DateTime.UtcNow;

            var order = new Order
            {
                PharmacyId = pharmacyId,
                UserId = manager.Id,
                OrderNumber = await GenerateOrderNumberAsync(),
                OrderType = "POS",
                Subtotal = subtotal,
                Tax = tax,
                Discount = 0m,
                DeliveryFee = 0m,
                TotalAmount = subtotal + tax,
                PaymentStatus = "PAID",
                PaymentMethod = paymentMethod,
                DeliveryStatus = OrderDeliveryStatuses.NotRequired,
                IsB2BOrder = false,
                Status = OrderStatuses.Completed,
                OrderStatus = OrderStatuses.Completed,
                CreatedAt = now,
                UpdatedAt = now
            };

            using var transaction = await _context.Database.BeginTransactionAsync();

            _context.Orders.Add(order);

            foreach (var line in quantitiesByMedicine)
            {
                var medicine = medicineById[line.MedicineId];

                // FEFO deduction across the branch's active batches (earliest expiry first).
                var deductions = await _deduction.DeductStockFEFOAsync(
                    pharmacyId, medicine.Id, line.Quantity);

                foreach (var deduction in deductions)
                {
                    var lineTotal = Math.Round(medicine.Price * deduction.DeductedQuantity, 2);

                    _context.OrderItems.Add(new OrderItem
                    {
                        OrderId = order.Id,
                        MedicineId = medicine.Id,
                        BatchId = deduction.BatchId,
                        Quantity = deduction.DeductedQuantity,
                        UnitPrice = medicine.Price,
                        TotalPrice = lineTotal,
                        LineTotal = lineTotal,
                        CreatedAt = now
                    });
                }
            }

            _context.Payments.Add(new Payment
            {
                OrderId = order.Id,
                PharmacyId = pharmacyId,
                Amount = order.TotalAmount,
                Currency = "BDT",
                PaymentMethod = paymentMethod,
                Status = "PAID",
                GatewayTransactionId = $"POS-{order.OrderNumber}",
                CreatedAt = now
            });

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            _logger.LogInformation(
                "Manager {UserId} completed POS sale {OrderNumber}: {LineCount} product(s), total {Total}.",
                manager.Id, order.OrderNumber, quantitiesByMedicine.Count, order.TotalAmount);

            return order;
        }

        private async Task<string> GenerateOrderNumberAsync()
        {
            var dateStamp = DateTime.UtcNow.ToString("yyyyMMdd");

            for (var attempt = 0; attempt < 5; attempt++)
            {
                var candidate = $"POS-{dateStamp}-{Random.Shared.Next(1000, 10000)}";
                if (!await _context.Orders.AnyAsync(o => o.OrderNumber == candidate))
                {
                    return candidate;
                }
            }

            return $"POS-{DateTime.UtcNow:yyyyMMddHHmmss}-{Random.Shared.Next(1000, 9999)}";
        }

        private static string NormalisePaymentMethod(string? method)
        {
            var value = (method ?? string.Empty).Trim().ToUpperInvariant();
            return value switch
            {
                "CASH" => "CASH",
                "CARD" => "CARD",
                _ => throw new InvalidOperationException("Payment method must be either CASH or CARD.")
            };
        }
    }
}
