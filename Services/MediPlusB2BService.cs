using MediGuard.Data;
using MediGuard.Models;
using MediGuard.Models.ViewModels;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace MediGuard.Services
{
    public class MediPlusB2BService : IMediPlusB2BService
    {
        private readonly ApplicationDbContext _context;

        public MediPlusB2BService(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<(bool Success, string Message, Guid? OrderId)> CreateB2BOrderAsync(B2BOrderViewModel model)
        {
            if (model == null || model.Items == null || !model.Items.Any())
            {
                return (false, "Order details or order items cannot be empty.", null);
            }

            if (model.PurchaserPharmacyId == Guid.Empty)
            {
                return (false, "No pharmacy branch is linked to your account.", null);
            }

            if (model.PurchaserPharmacyId == model.SupplierPharmacyId)
            {
                return (false, "Purchaser and Supplier pharmacies cannot be the same.", null);
            }

            // 1. Fetch Purchaser & Supplier Pharmacies
            var purchaser = await _context.Pharmacies.FirstOrDefaultAsync(p => p.Id == model.PurchaserPharmacyId);
            var supplier = await _context.Pharmacies.FirstOrDefaultAsync(p => p.Id == model.SupplierPharmacyId);

            if (purchaser == null)
            {
                return (false, "Purchaser pharmacy not found.", null);
            }

            if (supplier == null)
            {
                return (false, "Supplier pharmacy not found.", null);
            }

            // 2. Acceptance Criteria Check: Both Purchaser and Supplier MUST have Active Medi+ status
            if (!purchaser.IsMediPlusActive)
            {
                return (false, "Purchaser pharmacy does not have an active Medi+ subscription.", null);
            }

            if (!supplier.IsMediPlusActive)
            {
                return (false, "Supplier pharmacy does not have an active Medi+ subscription.", null);
            }

            // 3. Collapse duplicate lines that target the same batch and reject non-positive
            //    quantities up front, so a tampered payload cannot split a batch across lines to
            //    sneak past the per-batch stock check below.
            var requestedByBatch = new Dictionary<Guid, int>();
            foreach (var item in model.Items)
            {
                if (item == null || item.BatchId == Guid.Empty)
                {
                    return (false, "One or more order lines are missing a batch.", null);
                }

                if (item.Quantity <= 0)
                {
                    return (false, "Quantity must be at least 1 for every order line.", null);
                }

                requestedByBatch.TryGetValue(item.BatchId, out var alreadyRequested);
                requestedByBatch[item.BatchId] = alreadyRequested + item.Quantity;
            }

            // 4. Load the referenced batches (tracking, so we can reserve stock) and validate each
            //    against authoritative server state. Price and medicine id come from the database,
            //    never from the client.
            var batchIds = requestedByBatch.Keys.ToList();
            var today = DateTime.UtcNow.Date;
            var batches = await _context.Batches
                .Include(b => b.Medicine)
                .Where(b => batchIds.Contains(b.Id))
                .ToListAsync();
            var batchById = batches.ToDictionary(b => b.Id);

            var reservations = new List<(Batch Batch, int Quantity, decimal UnitPrice)>();
            foreach (var request in requestedByBatch)
            {
                if (!batchById.TryGetValue(request.Key, out var batch))
                {
                    return (false, "One or more selected batches are no longer available.", null);
                }

                if (batch.PharmacyId != model.SupplierPharmacyId)
                {
                    return (false, $"Batch {batch.BatchNumber} does not belong to the selected partner pharmacy.", null);
                }

                if (!string.Equals(batch.Status, "ACTIVE", StringComparison.OrdinalIgnoreCase))
                {
                    return (false, $"Batch {batch.BatchNumber} is no longer active.", null);
                }

                if (batch.ExpiryDate.Date <= today)
                {
                    return (false, $"Batch {batch.BatchNumber} has expired and can no longer be ordered.", null);
                }

                if (batch.Medicine == null || !batch.Medicine.IsActive)
                {
                    return (false, $"Batch {batch.BatchNumber} refers to a medicine that is no longer available.", null);
                }

                if (request.Value > batch.RemainingQuantity)
                {
                    return (false, $"Only {batch.RemainingQuantity} unit(s) of batch {batch.BatchNumber} are available.", null);
                }

                reservations.Add((batch, request.Value, batch.SellingPrice));
            }

            using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                decimal totalAmount = reservations.Sum(r => r.Quantity * r.UnitPrice);

                // 5. Create Inter-Pharmacy Order Record
                var order = new Order
                {
                    Id = Guid.NewGuid(),
                    PharmacyId = model.PurchaserPharmacyId,       // PurchaserId
                    SupplierPharmacyId = model.SupplierPharmacyId, // SupplierId
                    IsB2BOrder = true,                             // is_b2b_order = true
                    OrderNumber = $"B2B-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid().ToString("N")[..6].ToUpper()}",
                    OrderType = "B2B_MEDI_PLUS",
                    Subtotal = totalAmount,
                    TotalAmount = totalAmount,
                    PaymentStatus = "UNPAID",
                    PaymentMethod = "ONLINE",
                    ShippingAddress = model.ShippingAddress,
                    OrderStatus = "PENDING",
                    DeliveryStatus = "PENDING",
                    Notes = model.Notes,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow,
                    OrderItems = reservations.Select(r => new OrderItem
                    {
                        Id = Guid.NewGuid(),
                        MedicineId = r.Batch.MedicineId,
                        BatchId = r.Batch.Id,
                        Quantity = r.Quantity,
                        UnitPrice = r.UnitPrice,
                        TotalPrice = Math.Round(r.Quantity * r.UnitPrice, 2),
                        LineTotal = Math.Round(r.Quantity * r.UnitPrice, 2),
                        CreatedAt = DateTime.UtcNow
                    }).ToList()
                };

                await _context.Orders.AddAsync(order);

                // 6. Reserve supplier stock so the same units cannot be sold twice while the
                //    order is still unpaid/pending. Mirrors the B2C reservation path.
                foreach (var reservation in reservations)
                {
                    var batch = reservation.Batch;
                    batch.Quantity = Math.Max(0, batch.Quantity - reservation.Quantity);
                    batch.RemainingQuantity = Math.Max(0, batch.RemainingQuantity - reservation.Quantity);

                    if (batch.RemainingQuantity == 0)
                    {
                        batch.Status = "EXHAUSTED";
                    }

                    batch.UpdatedAt = DateTime.UtcNow;
                }

                // 7. Create Matching Delivery Entry with delivery_type = "B2B".
                //    The supplier dispatches the goods, so the delivery belongs to the supplier
                //    branch; PharmacyId is a required FK and must be a real pharmacy.
                var delivery = new Delivery
                {
                    Id = Guid.NewGuid(),
                    PharmacyId = model.SupplierPharmacyId,
                    OrderId = order.Id,
                    DeliveryType = "B2B",  // delivery_type = "B2B"
                    Status = "PENDING",
                    DeliveryAddress = model.ShippingAddress,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                };

                await _context.Deliveries.AddAsync(delivery);

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return (true, "Medi+ B2B order created successfully.", order.Id);
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                return (false, $"Error processing B2B order: {ex.Message}", null);
            }
        }

        public async Task<(bool Success, string Message, Guid? OrderId, string? OrderNumber)> CreateB2BOrderFromMedicinesAsync(
            Guid purchaserPharmacyId,
            Guid supplierPharmacyId,
            IReadOnlyList<(Guid MedicineId, int Quantity)> lines,
            string shippingAddress,
            string? notes,
            bool createPaymentLedgerEntry)
        {
            if (lines == null || !lines.Any())
            {
                return (false, "Order lines cannot be empty.", null, null);
            }

            if (purchaserPharmacyId == Guid.Empty)
            {
                return (false, "The authenticated partner pharmacy could not be resolved.", null, null);
            }

            if (supplierPharmacyId == Guid.Empty || purchaserPharmacyId == supplierPharmacyId)
            {
                return (false, "A valid supplier pharmacy (different from the buyer) is required.", null, null);
            }

            var purchaser = await _context.Pharmacies.AsNoTracking().FirstOrDefaultAsync(p => p.Id == purchaserPharmacyId);
            var supplier = await _context.Pharmacies.AsNoTracking().FirstOrDefaultAsync(p => p.Id == supplierPharmacyId);

            if (purchaser == null || supplier == null)
            {
                return (false, "Purchaser or supplier pharmacy not found.", null, null);
            }

            // API access is governed by the B2B module flag; the UI catalogue additionally
            // requires Medi+, so both checks apply to keep the two paths consistent.
            if (!purchaser.IsB2BEnabled || !string.Equals(purchaser.B2BStatus, "ACTIVE", StringComparison.OrdinalIgnoreCase))
            {
                return (false, "Purchaser pharmacy does not have active B2B access.", null, null);
            }

            if (!supplier.IsB2BEnabled || !string.Equals(supplier.B2BStatus, "ACTIVE", StringComparison.OrdinalIgnoreCase))
            {
                return (false, "Supplier pharmacy does not have active B2B access.", null, null);
            }

            if (!purchaser.IsMediPlusActive || !supplier.IsMediPlusActive)
            {
                return (false, "Both pharmacies must hold an active Medi+ subscription.", null, null);
            }

            // Collapse duplicate medicine lines so a split request cannot bypass the stock check.
            var requestedByMedicine = new Dictionary<Guid, int>();
            foreach (var line in lines)
            {
                if (line.MedicineId == Guid.Empty)
                {
                    return (false, "One or more order lines are missing a medicine id.", null, null);
                }

                if (line.Quantity <= 0)
                {
                    return (false, "Quantity must be at least 1 for every order line.", null, null);
                }

                requestedByMedicine.TryGetValue(line.MedicineId, out var alreadyRequested);
                requestedByMedicine[line.MedicineId] = alreadyRequested + line.Quantity;
            }

            // Allocate supplier batches in FEFO order. Tracking query: the reservations below
            // must be persisted with the order in the same transaction.
            var today = DateTime.UtcNow.Date;
            var medicineIds = requestedByMedicine.Keys.ToList();
            var candidateBatches = await _context.Batches
                .Include(b => b.Medicine)
                .Where(b => b.PharmacyId == supplierPharmacyId
                            && medicineIds.Contains(b.MedicineId)
                            && b.Status == "ACTIVE"
                            && b.ExpiryDate > today
                            && b.RemainingQuantity > 0
                            && b.Medicine != null && b.Medicine.IsActive)
                .OrderBy(b => b.ExpiryDate)
                .ThenBy(b => b.CreatedAt)
                .ToListAsync();

            var reservations = new List<(Batch Batch, int Quantity, decimal UnitPrice)>();
            foreach (var request in requestedByMedicine)
            {
                var remaining = request.Value;

                foreach (var batch in candidateBatches.Where(b => b.MedicineId == request.Key))
                {
                    if (remaining <= 0)
                    {
                        break;
                    }

                    var take = Math.Min(batch.RemainingQuantity, remaining);
                    reservations.Add((batch, take, batch.SellingPrice));
                    remaining -= take;
                }

                if (remaining > 0)
                {
                    return (false, $"Insufficient supplier stock for medicine {request.Key}: short by {remaining} unit(s).", null, null);
                }
            }

            using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                decimal totalAmount = reservations.Sum(r => r.Quantity * r.UnitPrice);

                var order = new Order
                {
                    Id = Guid.NewGuid(),
                    PharmacyId = purchaserPharmacyId,
                    SupplierPharmacyId = supplierPharmacyId,
                    IsB2BOrder = true,
                    OrderNumber = $"B2B-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid().ToString("N")[..6].ToUpper()}",
                    OrderType = "B2B_MEDI_PLUS",
                    Subtotal = totalAmount,
                    TotalAmount = totalAmount,
                    PaymentStatus = "UNPAID",
                    PaymentMethod = "ONLINE",
                    ShippingAddress = shippingAddress,
                    OrderStatus = "PENDING",
                    DeliveryStatus = "PENDING",
                    Notes = notes,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow,
                    OrderItems = reservations.Select(r => new OrderItem
                    {
                        Id = Guid.NewGuid(),
                        MedicineId = r.Batch.MedicineId,
                        BatchId = r.Batch.Id,
                        Quantity = r.Quantity,
                        UnitPrice = r.UnitPrice,
                        TotalPrice = Math.Round(r.Quantity * r.UnitPrice, 2),
                        LineTotal = Math.Round(r.Quantity * r.UnitPrice, 2),
                        CreatedAt = DateTime.UtcNow
                    }).ToList()
                };

                await _context.Orders.AddAsync(order);

                // Reserve supplier stock; mirrors the UI B2B path so units cannot be sold twice.
                foreach (var reservation in reservations)
                {
                    var batch = reservation.Batch;
                    batch.Quantity = Math.Max(0, batch.Quantity - reservation.Quantity);
                    batch.RemainingQuantity = Math.Max(0, batch.RemainingQuantity - reservation.Quantity);

                    if (batch.RemainingQuantity == 0)
                    {
                        batch.Status = "EXHAUSTED";
                    }

                    batch.UpdatedAt = DateTime.UtcNow;
                }

                // Supplier dispatches the goods; PharmacyId is a required FK.
                var delivery = new Delivery
                {
                    Id = Guid.NewGuid(),
                    PharmacyId = supplierPharmacyId,
                    OrderId = order.Id,
                    DeliveryType = "B2B",
                    Status = "PENDING",
                    DeliveryAddress = shippingAddress,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                };

                await _context.Deliveries.AddAsync(delivery);

                // Ledger row for wholesale settlement tracking (counterparties settle offline).
                // Attributed to the supplier, who holds the receivable.
                if (createPaymentLedgerEntry)
                {
                    var payment = new Payment
                    {
                        Id = Guid.NewGuid(),
                        OrderId = order.Id,
                        PharmacyId = supplierPharmacyId,
                        Amount = totalAmount,
                        Currency = "USD",
                        PaymentMethod = "BANK",
                        Status = "PENDING",
                        CreatedAt = DateTime.UtcNow
                    };

                    await _context.Payments.AddAsync(payment);
                }

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return (true, "B2B order created via API.", order.Id, order.OrderNumber);
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                return (false, $"Error processing B2B order: {ex.Message}", null, null);
            }
        }
    }
}