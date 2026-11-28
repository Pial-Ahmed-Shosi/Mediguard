using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using MediGuard.Data;
using MediGuard.Extensions;
using MediGuard.Models;
using MediGuard.Models.ViewModels;
using MediGuard.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace MediGuard.Controllers
{
    [Authorize]
    public class OrderController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly ICartService _cart;
        private readonly IConfiguration _configuration;

        public OrderController(ApplicationDbContext context, ICartService cart, IConfiguration configuration)
        {
            _context = context;
            _cart = cart;
            _configuration = configuration;
        }

        private string? CurrentUserId => User.FindFirstValue(ClaimTypes.NameIdentifier);

        // GET: /Order?filter=active|completed|cancelled|all
        [HttpGet]
        public async Task<IActionResult> Index(string filter = "active")
        {
            var userId = CurrentUserId;
            if (string.IsNullOrWhiteSpace(userId))
            {
                return Challenge();
            }

            filter = string.IsNullOrWhiteSpace(filter) ? "active" : filter.Trim().ToLowerInvariant();
            if (filter is not ("active" or "completed" or "cancelled" or "all"))
            {
                filter = "active";
            }

            var query = _context.Orders
                .AsNoTracking()
                .Include(o => o.Pharmacy)
                .Include(o => o.OrderItems)
                    .ThenInclude(i => i.Medicine)
                .Where(o => o.CustomerId == userId || o.UserId == userId);

            var rows = await query
                .OrderByDescending(o => o.CreatedAt)
                .Take(200)
                .ToListAsync();

            var all = rows
                .Select(o => BuildListItem(o, rows))
                .ToList();

            var model = new OrderListViewModel
            {
                Filter = filter,
                ActiveCount = all.Count(o => OrderPresentation.IsOpen(o.Status)),
                CompletedCount = all.Count(o => OrderStatuses.Normalize(o.Status) == OrderStatuses.Completed),
                CancelledCount = all.Count(o => OrderStatuses.Normalize(o.Status) == OrderStatuses.Cancelled),
            };

            model.Orders = filter switch
            {
                "active" => all.Where(o => OrderPresentation.IsOpen(o.Status)).ToList(),
                "completed" => all.Where(o => OrderStatuses.Normalize(o.Status) == OrderStatuses.Completed).ToList(),
                "cancelled" => all.Where(o => OrderStatuses.Normalize(o.Status) == OrderStatuses.Cancelled).ToList(),
                _ => all,
            };

            return View(model);
        }

        // GET: /Order/Details/{id}
        [HttpGet]
        public async Task<IActionResult> Details(Guid id)
        {
            var order = await LoadOrderAsync(id);
            if (order == null)
            {
                return NotFound();
            }

            var userId = CurrentUserId!;
            var delivery = await _context.Deliveries
                .AsNoTracking()
                .Include(d => d.Deliveryman)
                .FirstOrDefaultAsync(d => d.OrderId == order.Id);

            var prescription = await _context.Prescriptions
                .AsNoTracking()
                .Where(p => p.OrderId == order.Id)
                .OrderByDescending(p => p.CreatedAt)
                .FirstOrDefaultAsync();

            var payment = await _context.Payments
                .AsNoTracking()
                .Where(p => p.OrderId == order.Id)
                .OrderByDescending(p => p.CreatedAt)
                .FirstOrDefaultAsync();

            // Pharmacy has no phone column; the counter number is the staff account's.
            var pharmacyPhone = await _context.Users
                .AsNoTracking()
                .Where(u => u.PharmacyId == order.PharmacyId && u.IsActive && u.PhoneNumber != null && u.PhoneNumber != "")
                .Select(u => u.PhoneNumber)
                .FirstOrDefaultAsync();

            var model = new OrderTrackingViewModel
            {
                OrderId = order.Id,
                OrderNumber = order.OrderNumber,
                PlacedAtUtc = order.CreatedAt,
                Status = order.OrderStatus ?? order.Status,
                PharmacyName = order.Pharmacy?.Name ?? "MediGuard pharmacy",
                PharmacyAddress = order.Pharmacy == null
                    ? null
                    : $"{order.Pharmacy.Address}, {order.Pharmacy.City}",
                PharmacyPhone = pharmacyPhone,
                PharmacyLicense = order.Pharmacy?.LicenseNumber,
                Items = BuildLines(order),
                Subtotal = order.Subtotal,
                DeliveryFee = order.DeliveryFee,
                TotalAmount = order.TotalAmount,
                PaymentStatus = order.PaymentStatus,
                PaymentMethod = order.PaymentMethod,
                TransactionReference = payment?.GatewayTransactionId,
                IsHomeDelivery = !string.Equals(
                    OrderDeliveryStatuses.Normalize(order.DeliveryStatus),
                    OrderDeliveryStatuses.NotRequired,
                    StringComparison.Ordinal),
                ShippingAddress = order.ShippingAddress,
                Instructions = order.Notes,
                DeliveryStatus = OrderDeliveryStatuses.Normalize(order.DeliveryStatus),
                RecipientPhone = delivery?.RecipientPhone,
                RiderName = delivery?.Deliveryman?.FullName ?? string.Empty,
                RiderPhone = delivery?.Deliveryman?.PhoneNumber ?? delivery?.RecipientPhone,
                RiderPhotoUrl = delivery?.Deliveryman?.ProfilePhotoUrl,
                RiderAssignedText = delivery?.AssignedAt == null ? null : OrderPresentation.Stamp(delivery.AssignedAt.Value),
                RequiresPrescription = order.OrderItems.Any(i => i.Medicine?.RequiresPrescription == true),
                PrescriptionStatus = prescription?.Status,
                PrescriptionNote = prescription?.Status == "REJECTED"
                    ? prescription.RejectionReason
                    : prescription?.Notes,
                PrescriptionFileUrl = prescription == null
                    ? null
                    : PrescriptionDocumentLink.Resolve(
                        prescription.FilePath,
                        prescription.Id,
                        _configuration["Supabase:Url"],
                        _configuration["Supabase:BucketName"]),
            };

            model.Steps = BuildSteps(model, prescription?.VerifiedAt, delivery?.CompletedAt);

            return View(model);
        }

        // GET: /Order/Invoice/{id}
        [HttpGet]
        public async Task<IActionResult> Invoice(Guid id)
        {
            var order = await LoadOrderAsync(id);
            if (order == null)
            {
                return NotFound();
            }

            var customer = await _context.Users
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == (order.CustomerId ?? order.UserId));

            var payment = await _context.Payments
                .AsNoTracking()
                .Where(p => p.OrderId == order.Id)
                .OrderByDescending(p => p.CreatedAt)
                .FirstOrDefaultAsync();

            var model = new OrderInvoiceViewModel
            {
                OrderId = order.Id,
                OrderNumber = order.OrderNumber,
                PlacedAtUtc = order.CreatedAt,
                CustomerName = customer?.FullName ?? (User.Identity?.Name ?? "Customer"),
                CustomerPhone = customer?.PhoneNumber,
                CustomerEmail = customer?.Email,
                ShippingAddress = order.ShippingAddress,
                PharmacyName = order.Pharmacy?.Name ?? "MediGuard pharmacy",
                PharmacyAddress = order.Pharmacy == null
                    ? null
                    : $"{order.Pharmacy.Address}, {order.Pharmacy.City}",
                PharmacyLicense = order.Pharmacy?.LicenseNumber,
                Items = BuildLines(order),
                Subtotal = order.Subtotal,
                DeliveryFee = order.DeliveryFee,
                TotalAmount = order.TotalAmount,
                PaymentStatus = order.PaymentStatus,
                PaymentMethod = order.PaymentMethod,
                TransactionReference = payment?.GatewayTransactionId,
            };

            return View(model);
        }

        // POST: /Order/ReOrder/{id}
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ReOrder(Guid id)
        {
            var userId = CurrentUserId;
            if (string.IsNullOrWhiteSpace(userId))
            {
                return Challenge();
            }

            var order = await LoadOrderAsync(id);
            if (order == null)
            {
                return NotFound();
            }

            var medicineIds = order.OrderItems.Select(i => i.MedicineId).Distinct().ToList();
            var listings = await _context.StorefrontProducts
                .Where(p => p.PharmacyId == order.PharmacyId && p.MedicineId != null && medicineIds.Contains(p.MedicineId.Value) && p.IsActive)
                .ToListAsync();

            var wanted = order.OrderItems
                .GroupBy(i => i.MedicineId)
                .Select(g => new { MedicineId = g.Key, Quantity = g.Sum(i => i.Quantity) })
                .ToList();

            var added = 0;
            var skipped = new List<string>();

            foreach (var entry in wanted)
            {
                var listing = listings.FirstOrDefault(p => p.MedicineId == entry.MedicineId);
                if (listing == null)
                {
                    skipped.Add("a medicine that is no longer listed by this pharmacy");
                    continue;
                }

                var result = await _cart.AddAsync(userId, listing.Id, Math.Min(entry.Quantity, 20));
                if (result.Success)
                {
                    added++;
                }
                else
                {
                    skipped.Add(listing.BrandName);
                }
            }

            TempData["CartNotice"] = added == 0
                ? "Nothing could be re-added - the pharmacy no longer stocks these items."
                : skipped.Count == 0
                    ? $"Added {added} item(s) back to your cart."
                    : $"Added {added} item(s) to your cart. Not available: {string.Join(", ", skipped)}.";

            return RedirectToAction("Index", "Cart");
        }

        // POST: /Order/Cancel/{id}
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Cancel(Guid id, string? reason)
        {
            var userId = CurrentUserId;
            if (string.IsNullOrWhiteSpace(userId))
            {
                return Challenge();
            }

            var order = await _context.Orders
                .Include(o => o.OrderItems)
                .FirstOrDefaultAsync(o => o.Id == id && (o.CustomerId == userId || o.UserId == userId));

            if (order == null)
            {
                return NotFound();
            }

            var status = OrderStatuses.Normalize(order.OrderStatus ?? order.Status);
            if (status is not (OrderStatuses.PendingApproval or OrderStatuses.Approved))
            {
                TempData["OrderError"] = "The pharmacy has already started preparing this order, so it can no longer be cancelled here. Please call the pharmacy.";
                return RedirectToAction(nameof(Details), new { id });
            }

            using var transaction = await _context.Database.BeginTransactionAsync();

            var batchIds = order.OrderItems.Select(i => i.BatchId).Distinct().ToList();
            var batches = await _context.Batches.Where(b => batchIds.Contains(b.Id)).ToListAsync();
            var expiryCutoff = DateTime.UtcNow.Date;

            foreach (var item in order.OrderItems)
            {
                var batch = batches.FirstOrDefault(b => b.Id == item.BatchId);
                if (batch == null)
                {
                    continue;
                }

                batch.Quantity += item.Quantity;
                batch.RemainingQuantity = batch.Quantity;
                batch.UpdatedAt = DateTime.UtcNow;

                if (batch.Status == "EXHAUSTED" && batch.ExpiryDate.Date > expiryCutoff)
                {
                    batch.Status = "ACTIVE";
                }
            }

            var medicineIds = order.OrderItems.Select(i => i.MedicineId).Distinct().ToList();
            var listings = await _context.StorefrontProducts
                .Where(p => p.PharmacyId == order.PharmacyId && p.MedicineId != null && medicineIds.Contains(p.MedicineId.Value))
                .ToListAsync();

            foreach (var group in order.OrderItems.GroupBy(i => i.MedicineId))
            {
                var listing = listings.FirstOrDefault(p => p.MedicineId == group.Key);
                if (listing != null)
                {
                    listing.StockQuantity += group.Sum(i => i.Quantity);
                }
            }

            order.Status = OrderStatuses.Cancelled;
            order.OrderStatus = OrderStatuses.Cancelled;
            order.DeliveryStatus = OrderDeliveryStatuses.Cancelled;
            order.UpdatedAt = DateTime.UtcNow;

            var delivery = await _context.Deliveries.FirstOrDefaultAsync(d => d.OrderId == order.Id);
            if (delivery != null)
            {
                delivery.Status = DeliveryStatuses.Cancelled;
                delivery.CancellationReason = string.IsNullOrWhiteSpace(reason)
                    ? "Cancelled by customer before preparation."
                    : reason.Trim();
                delivery.UpdatedAt = DateTime.UtcNow;
            }

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            TempData["OrderNotice"] = $"Order {order.OrderNumber} is cancelled and the reserved stock is back on the shelf.";
            return RedirectToAction(nameof(Index), new { filter = "cancelled" });
        }

        // ================================================================
        // Manager fulfillment board (online B2C orders only, never POS)
        // ================================================================

        // GET: /Order/Queue?status=OPEN|PENDING|PREPARING|READY_FOR_PICKUP|IN_TRANSIT|COMPLETED|CANCELLED|ALL
        [HttpGet]
        [Authorize(Roles = "Pharmacy Manager,Manager")]
        public async Task<IActionResult> Queue(string? status)
        {
            var pharmacyId = this.ResolvePharmacyId();
            if (pharmacyId == Guid.Empty)
            {
                TempData["OrderError"] = "No pharmacy branch is linked to your account.";
                return RedirectToAction("Index", "Dashboard");
            }

            var tab = OrderQueueTabs.Normalize(status);

            // Online orders of this branch: POS walk-in sales and Medi+ B2B are excluded.
            var baseQuery = _context.Orders
                .AsNoTracking()
                .Where(o => o.PharmacyId == pharmacyId
                         && o.OrderType != "POS"
                         && o.OrderType != "B2B_MEDI_PLUS"
                         && !o.IsB2BOrder);

            var rawStatuses = await baseQuery
                .Select(o => new { o.Id, Raw = o.OrderStatus != null ? o.OrderStatus : o.Status })
                .ToListAsync();

            var canonicalById = rawStatuses
                .ToDictionary(r => r.Id, r => OrderStatuses.Normalize(r.Raw));

            var counts = new Dictionary<string, int>();
            foreach (var (key, _) in OrderQueueTabs.Definitions)
            {
                var bucket = OrderQueueTabs.StoredStatusesFor(key);
                counts[key] = bucket.Count == 0
                    ? canonicalById.Count
                    : canonicalById.Values.Count(v => bucket.Contains(v, StringComparer.OrdinalIgnoreCase));
            }

            var tabBucket = OrderQueueTabs.StoredStatusesFor(tab);
            var orderedIds = canonicalById
                .Where(kv => tabBucket.Count == 0 || tabBucket.Contains(kv.Value, StringComparer.OrdinalIgnoreCase))
                .Select(kv => kv.Key)
                .ToList();

            var orders = await _context.Orders
                .AsNoTracking()
                .Include(o => o.OrderItems).ThenInclude(i => i.Medicine)
                .Include(o => o.Customer)
                .Include(o => o.User)
                .Include(o => o.AssignedDeliveryman)
                .Include(o => o.Deliveryman)
                .Where(o => orderedIds.Contains(o.Id))
                .OrderByDescending(o => o.CreatedAt)
                .Take(100)
                .ToListAsync();

            // Latest prescription attached to any of the shown orders.
            var shownIds = orders.Select(o => o.Id).ToList();
            var prescriptions = await _context.Prescriptions
                .AsNoTracking()
                .Where(p => shownIds.Contains(p.OrderId))
                .ToListAsync();
            var latestScript = prescriptions
                .GroupBy(p => p.OrderId)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(p => p.CreatedAt).First());

            var riderSpellings = ApplicationRoles.SpellingsOf(ApplicationRoles.Deliveryman);
            var riders = await _context.Users
                .AsNoTracking()
                .Where(u => u.PharmacyId == pharmacyId && u.IsActive && riderSpellings.Contains(u.Role))
                .OrderBy(u => u.FullName)
                .Select(u => new QueueRiderOption { Id = u.Id, FullName = u.FullName })
                .ToListAsync();

            var supabaseUrl = _configuration["Supabase:Url"];
            var supabaseBucket = _configuration["Supabase:BucketName"];

            var model = new OrderQueueViewModel
            {
                Status = tab,
                Counts = counts,
                Riders = riders,
                Orders = orders.Select(o =>
                {
                    var canonical = OrderStatuses.Normalize(o.OrderStatus ?? o.Status);
                    var delivery = OrderDeliveryStatuses.Normalize(o.DeliveryStatus);
                    var isHome = delivery != OrderDeliveryStatuses.NotRequired;
                    var hasRider = !string.IsNullOrWhiteSpace(o.AssignedDeliverymanId) || !string.IsNullOrWhiteSpace(o.DeliverymanId);
                    latestScript.TryGetValue(o.Id, out var script);

                    return new OrderQueueRowViewModel
                    {
                        OrderId = o.Id,
                        OrderNumber = o.OrderNumber,
                        PlacedAtUtc = o.CreatedAt,
                        CustomerName = o.Customer?.FullName ?? o.User?.FullName ?? "Customer",
                        CustomerPhone = o.Customer?.PhoneNumber ?? o.User?.PhoneNumber,
                        ItemsSummary = BuildItemsSummary(o),
                        UnitCount = o.OrderItems.Sum(i => i.Quantity),
                        TotalAmount = o.TotalAmount,
                        PaymentStatus = o.PaymentStatus,
                        PaymentMethod = o.PaymentMethod,
                        Status = canonical,
                        DeliveryStatus = delivery,
                        IsHomeDelivery = isHome,
                        ShippingAddress = o.ShippingAddress,
                        RequiresPrescription = o.OrderItems.Any(i => i.Medicine?.RequiresPrescription == true),
                        PrescriptionStatus = script?.Status,
                        PrescriptionFileUrl = script == null
                            ? null
                            : PrescriptionDocumentLink.Resolve(script.FilePath, script.Id, supabaseUrl, supabaseBucket),
                        AssignedDeliverymanId = o.AssignedDeliverymanId ?? o.DeliverymanId,
                        RiderName = o.AssignedDeliveryman?.FullName ?? o.Deliveryman?.FullName ?? string.Empty,
                        AvailableActions = AvailableActionsFor(canonical, isHome, hasRider),
                    };
                }).ToList(),
            };

            return View(model);
        }

        // POST: /Order/UpdateFulfillmentStatus  (JSON: { orderId, newStatus })
        [HttpPost]
        [Authorize(Roles = "Pharmacy Manager,Manager")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateFulfillmentStatus([FromBody] UpdateFulfillmentStatusDto dto)
        {
            var pharmacyId = this.ResolvePharmacyId();
            if (pharmacyId == Guid.Empty || dto == null || dto.OrderId == Guid.Empty)
            {
                return BadRequest(new { success = false, message = "Invalid request." });
            }

            var token = (dto.NewStatus ?? string.Empty).Trim().ToUpperInvariant();
            var target = token switch
            {
                "PREPARING" or "IN_PREPARATION" => OrderStatuses.InPreparation,
                "READY_FOR_PICKUP" => OrderStatuses.ReadyForPickup,
                "OUT_FOR_DELIVERY" => OrderStatuses.OutForDelivery,
                "COMPLETED" => OrderStatuses.Completed,
                _ => string.Empty,
            };
            if (target.Length == 0)
            {
                return BadRequest(new { success = false, message = "Status must be PREPARING, READY_FOR_PICKUP, OUT_FOR_DELIVERY or COMPLETED." });
            }

            var order = await _context.Orders
                .Include(o => o.OrderItems).ThenInclude(i => i.Medicine)
                .FirstOrDefaultAsync(o => o.Id == dto.OrderId
                                       && o.PharmacyId == pharmacyId
                                       && o.OrderType != "POS"
                                       && o.OrderType != "B2B_MEDI_PLUS"
                                       && !o.IsB2BOrder);
            if (order == null)
            {
                return NotFound(new { success = false, message = "Online order not found in your branch." });
            }

            var current = OrderStatuses.Normalize(order.OrderStatus ?? order.Status);
            var delivery = OrderDeliveryStatuses.Normalize(order.DeliveryStatus);
            var isHome = delivery != OrderDeliveryStatuses.NotRequired;
            var hasRider = !string.IsNullOrWhiteSpace(order.AssignedDeliverymanId) || !string.IsNullOrWhiteSpace(order.DeliverymanId);

            if (!AvailableActionsFor(current, isHome, hasRider).Any(a => a.Value == target))
            {
                return BadRequest(new { success = false, message = $"An order that is {OrderPresentation.ShortLabel(current)} cannot move to {OrderPresentation.ShortLabel(target)}." });
            }

            var now = DateTime.UtcNow;
            order.OrderStatus = target;
            order.Status = target;
            order.UpdatedAt = now;

            var deliveryRow = await _context.Deliveries.FirstOrDefaultAsync(d => d.OrderId == order.Id);

            if (target == OrderStatuses.OutForDelivery)
            {
                // The parcel physically leaves the counter; the rider's own portal
                // then drives PICKED_UP -> IN_TRANSIT -> DONE on the delivery row.
                if (deliveryRow != null && deliveryRow.Status is DeliveryStatuses.Pending or DeliveryStatuses.Assigned)
                {
                    deliveryRow.DeliverymanId ??= order.AssignedDeliverymanId ?? order.DeliverymanId;
                    deliveryRow.Status = DeliveryStatuses.Assigned;
                    deliveryRow.AssignedAt ??= now;
                    deliveryRow.UpdatedAt = now;
                }
            }
            else if (target == OrderStatuses.Completed)
            {
                if (isHome)
                {
                    order.DeliveryStatus = OrderDeliveryStatuses.Delivered;
                    if (deliveryRow != null
                        && deliveryRow.Status != DeliveryStatuses.Done
                        && deliveryRow.Status != DeliveryStatuses.Cancelled)
                    {
                        deliveryRow.Status = DeliveryStatuses.Done;
                        deliveryRow.CompletedAt ??= now;
                        deliveryRow.UpdatedAt = now;
                    }
                }

                // Cash is settled when the hand-over happens, mirroring the rider flow.
                if (order.PaymentStatus != "PAID"
                    && (order.PaymentMethod == "CASH" || order.PaymentMethod == "COD"))
                {
                    order.PaymentStatus = "PAID";
                }
            }

            await _context.SaveChangesAsync();

            return Json(new
            {
                success = true,
                orderId = order.Id,
                orderNumber = order.OrderNumber,
                message = $"Order {order.OrderNumber} moved to {OrderPresentation.ShortLabel(target)}.",
            });
        }

        /// <summary>
        /// Legal manager transitions for the queue board, shared by GET and POST.
        /// Values are the canonical OrderStatuses strings so the POST guard
        /// (which normalizes its target) matches the options the GET rendered.
        /// </summary>
        private static List<(string Value, string Label)> AvailableActionsFor(string canonicalStatus, bool isHomeDelivery, bool hasRider)
        {
            var actions = new List<(string, string)>();
            switch (canonicalStatus)
            {
                case OrderStatuses.PendingApproval:
                case OrderStatuses.Approved:
                    actions.Add((OrderStatuses.InPreparation, "Mark as Preparing"));
                    actions.Add((OrderStatuses.ReadyForPickup, "Mark Ready for Pickup"));
                    actions.Add((OrderStatuses.Completed, "Mark Completed"));
                    break;
                case OrderStatuses.InPreparation:
                    actions.Add((OrderStatuses.ReadyForPickup, "Mark Ready for Pickup"));
                    actions.Add((OrderStatuses.Completed, "Mark Completed"));
                    break;
                case OrderStatuses.ReadyForPickup:
                    if (isHomeDelivery && hasRider) actions.Add((OrderStatuses.OutForDelivery, "Hand to Deliveryman"));
                    actions.Add((OrderStatuses.Completed, "Mark Completed"));
                    break;
                case OrderStatuses.OutForDelivery:
                    actions.Add((OrderStatuses.Completed, "Mark Completed"));
                    break;
            }
            return actions;
        }

        private static string BuildItemsSummary(Order order)
        {
            var groups = order.OrderItems
                .GroupBy(i => i.Medicine?.BrandName ?? "Medicine")
                .Select(g => new { Name = g.Key, Qty = g.Sum(i => i.Quantity) })
                .OrderByDescending(x => x.Qty)
                .ToList();
            if (groups.Count == 0) return "No items";

            var first = groups[0];
            var extra = groups.Count - 1;
            return extra == 0
                ? $"{first.Name} x{first.Qty}"
                : $"{first.Name} x{first.Qty} +{extra} more";
        }

        private async Task<Order?> LoadOrderAsync(Guid id)
        {
            var userId = CurrentUserId;
            if (string.IsNullOrWhiteSpace(userId) || id == Guid.Empty)
            {
                return null;
            }

            return await _context.Orders
                .AsNoTracking()
                .Include(o => o.Pharmacy)
                .Include(o => o.OrderItems)
                    .ThenInclude(i => i.Medicine)
                .Include(o => o.OrderItems)
                    .ThenInclude(i => i.Batch)
                .FirstOrDefaultAsync(o => o.Id == id && (o.CustomerId == userId || o.UserId == userId));
        }

        private static OrderListItemViewModel BuildListItem(Order order, IReadOnlyCollection<Order> allOrders)
        {
            var quantityByMedicine = order.OrderItems
                .GroupBy(i => i.MedicineId)
                .ToDictionary(g => g.Key, g => g.Sum(i => i.Quantity));

            var first = order.OrderItems.OrderBy(i => i.Medicine?.BrandName).FirstOrDefault();

            return new OrderListItemViewModel
            {
                OrderId = order.Id,
                OrderNumber = order.OrderNumber,
                PlacedAtUtc = order.CreatedAt,
                PharmacyName = order.Pharmacy?.Name ?? "MediGuard pharmacy",
                FirstItemName = first == null
                    ? null
                    : $"{first.Medicine?.BrandName ?? "Medicine"} x {quantityByMedicine[first.MedicineId]}"
                      + (order.OrderItems.Select(i => i.MedicineId).Distinct().Count() > 1 ? " +" : string.Empty),
                ItemCount = quantityByMedicine.Values.Sum(),
                TotalAmount = order.TotalAmount,
                Status = order.OrderStatus ?? order.Status,
                PaymentStatus = order.PaymentStatus,
                PaymentMethod = order.PaymentMethod,
                DeliveryStatus = order.DeliveryStatus,
                RequiresPrescription = order.OrderItems.Any(i => i.Medicine?.RequiresPrescription == true),
            };
        }

        private static List<OrderLineItemViewModel> BuildLines(Order order) =>
            order.OrderItems
                .GroupBy(i => new { i.MedicineId, i.UnitPrice })
                .Select(g => new OrderLineItemViewModel
                {
                    MedicineName = g.First().Medicine?.BrandName ?? "Medicine",
                    GenericName = g.First().Medicine?.GenericName,
                    Unit = g.First().Medicine?.Unit,
                    BatchNumber = string.Join(", ", g.Select(i => i.Batch?.BatchNumber).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct()),
                    Quantity = g.Sum(i => i.Quantity),
                    UnitPrice = g.Key.UnitPrice,
                    LineTotal = Math.Round(g.Sum(i => i.TotalPrice), 2),
                    RequiresPrescription = g.First().Medicine?.RequiresPrescription == true,
                })
                .OrderBy(l => l.MedicineName)
                .ToList();

        private static List<OrderStepViewModel> BuildSteps(
            OrderTrackingViewModel model,
            DateTime? prescriptionVerifiedAt,
            DateTime? deliveryCompletedAt)
        {
            var rank = OrderStatuses.Normalize(model.Status) switch
            {
                OrderStatuses.PendingApproval => 1,
                OrderStatuses.Approved => 2,
                OrderStatuses.InPreparation => 3,
                OrderStatuses.ReadyForPickup => 4,
                OrderStatuses.OutForDelivery => 5,
                OrderStatuses.Completed => 6,
                _ => 0,
            };

            var cancelled = OrderStatuses.Normalize(model.Status) == OrderStatuses.Cancelled;
            var steps = new List<OrderStepViewModel>
            {
                new()
                {
                    Title = "Placed",
                    Caption = "Order received by the pharmacy",
                    Done = true,
                    Current = false,
                    TimeText = OrderPresentation.Stamp(model.PlacedAtUtc),
                },
                new()
                {
                    Title = model.RequiresPrescription ? "Prescription check" : "Confirmed",
                    Caption = model.RequiresPrescription
                        ? "A pharmacist verifies your prescription"
                        : "The pharmacy accepted your order",
                    Done = rank >= 2 && !cancelled,
                    Current = rank == 1 && !cancelled,
                    TimeText = rank >= 2 && prescriptionVerifiedAt != null
                        ? OrderPresentation.Stamp(prescriptionVerifiedAt.Value)
                        : null,
                },
                new()
                {
                    Title = "Preparing",
                    Caption = "Medicines picked from the shelf",
                    Done = rank >= 3 && !cancelled,
                    Current = rank == 2 && !cancelled,
                },
            };

            if (model.IsHomeDelivery)
            {
                steps.Add(new OrderStepViewModel
                {
                    Title = "On the way",
                    Caption = "A rider collected your parcel",
                    Done = rank >= 5 && !cancelled,
                    Current = rank == 4 && !cancelled,
                    TimeText = rank >= 5 ? model.RiderAssignedText : null,
                });

                steps.Add(new OrderStepViewModel
                {
                    Title = "Delivered",
                    Caption = cancelled ? "Cancelled before delivery" : "Handed over at your address",
                    Done = rank >= 6 && !cancelled,
                    Current = rank == 5 && !cancelled,
                    TimeText = rank >= 6 && deliveryCompletedAt != null
                        ? OrderPresentation.Stamp(deliveryCompletedAt.Value)
                        : null,
                });
            }
            else
            {
                steps.Add(new OrderStepViewModel
                {
                    Title = "Ready for pickup",
                    Caption = cancelled ? "Cancelled before preparation" : "Collect at the pharmacy counter",
                    Done = rank >= 4 && !cancelled,
                    Current = rank == 3 && !cancelled,
                    TimeText = rank >= 4 && deliveryCompletedAt != null
                        ? OrderPresentation.Stamp(deliveryCompletedAt.Value)
                        : null,
                });
            }

            return steps;
        }
    }
}
