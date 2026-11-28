using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MediGuard.Data;
using MediGuard.Filters;
using MediGuard.Models;
using MediGuard.Models.ViewModels;

namespace MediGuard.Controllers
{
    [Authorize]
    public class NotificationController : Controller
    {
        private readonly ApplicationDbContext _context;

        public NotificationController(ApplicationDbContext context)
        {
            _context = context;
        }

        // GET: /Notification/Index - everything the signed-in account needs to know or do.
        // The feed is derived from live order and prescription state, so it is never stale.
        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
            {
                return Challenge();
            }

            var orders = await _context.Orders
                .AsNoTracking()
                .Include(o => o.OrderItems).ThenInclude(oi => oi.Medicine)
                .Include(o => o.Pharmacy)
                .Where(o => o.CustomerId == userId || o.UserId == userId)
                .OrderByDescending(o => o.CreatedAt)
                .Take(30)
                .ToListAsync();

            var orderIds = orders.Select(o => o.Id).ToList();

            var prescriptions = await _context.Prescriptions
                .AsNoTracking()
                .Where(p => p.CustomerId == userId || orderIds.Contains(p.OrderId))
                .OrderByDescending(p => p.CreatedAt)
                .Take(80)
                .ToListAsync();

            var latestByOrder = prescriptions
                .GroupBy(p => p.OrderId)
                .ToDictionary(g => g.Key, g => g.First());

            var items = new List<Models.ViewModels.NotificationItemViewModel>();

            foreach (var order in orders)
            {
                var rx = latestByOrder.TryGetValue(order.Id, out var found) ? found : null;
                var hasRxLine = order.OrderItems.Any(i => i.Medicine?.RequiresPrescription == true);
                var status = OrderStatuses.Normalize(order.OrderStatus ?? order.Status);
                var pharmacyName = order.Pharmacy?.Name ?? "the pharmacy";
                var lastTouched = order.UpdatedAt ?? order.CreatedAt;

                if (status == OrderStatuses.PendingApproval && !hasRxLine)
                {
                    items.Add(new Models.ViewModels.NotificationItemViewModel
                    {
                        Title = $"Order #{order.OrderNumber} is waiting to be confirmed",
                        Body = $"{pharmacyName} has not accepted this order yet.",
                        Icon = "bi-hourglass-split",
                        Tone = "info",
                        AtUtc = order.CreatedAt,
                        LinkUrl = $"/Order/Details/{order.Id}",
                        LinkLabel = "Track order",
                    });
                }

                if (hasRxLine && rx == null)
                {
                    items.Add(new Models.ViewModels.NotificationItemViewModel
                    {
                        Title = $"Upload the prescription for order #{order.OrderNumber}",
                        Body = "This order contains prescription medicines. The pharmacy cannot prepare it until you submit the doctor's prescription.",
                        Icon = "bi-file-earmark-medical",
                        Tone = "danger",
                        AtUtc = order.CreatedAt,
                        NeedsAction = true,
                        LinkUrl = $"/Prescription/Upload?orderId={order.Id}",
                        LinkLabel = "Upload prescription",
                    });
                }
                else if (hasRxLine && rx != null && !IsDecided(rx.Status))
                {
                    items.Add(new Models.ViewModels.NotificationItemViewModel
                    {
                        Title = $"Prescription under review for order #{order.OrderNumber}",
                        Body = $"A pharmacist at {pharmacyName} is checking your prescription.",
                        Icon = "bi-search",
                        Tone = "warning",
                        AtUtc = rx.CreatedAt,
                        LinkUrl = $"/Order/Details/{order.Id}",
                        LinkLabel = "Track order",
                    });
                }

                if (rx != null && IsDecided(rx.Status))
                {
                    var approved = string.Equals(rx.Status, "APPROVED", StringComparison.OrdinalIgnoreCase);
                    var note = approved ? rx.Notes : (rx.RejectionReason ?? rx.Notes);
                    items.Add(new Models.ViewModels.NotificationItemViewModel
                    {
                        Title = approved
                            ? $"Prescription approved for order #{order.OrderNumber}"
                            : $"Prescription rejected for order #{order.OrderNumber}",
                        Body = string.IsNullOrWhiteSpace(note)
                            ? (approved ? $"{pharmacyName} can now prepare your order." : $"{pharmacyName} could not accept this prescription.")
                            : note!,
                        Icon = approved ? "bi-check-circle" : "bi-x-circle",
                        Tone = approved ? "success" : "danger",
                        AtUtc = rx.VerifiedAt ?? rx.CreatedAt,
                        NeedsAction = !approved,
                        LinkUrl = approved ? $"/Order/Details/{order.Id}" : $"/Prescription/Upload?orderId={order.Id}",
                        LinkLabel = approved ? "Track order" : "Upload another copy",
                    });
                }

                if (status == OrderStatuses.ReadyForPickup || status == OrderStatuses.OutForDelivery)
                {
                    var payingCash = string.Equals(order.PaymentMethod, "CASH", StringComparison.OrdinalIgnoreCase);
                    items.Add(new Models.ViewModels.NotificationItemViewModel
                    {
                        Title = status == OrderStatuses.OutForDelivery
                            ? $"Order #{order.OrderNumber} is on the way"
                            : $"Order #{order.OrderNumber} is ready",
                        Body = status == OrderStatuses.OutForDelivery
                            ? $"A rider from {pharmacyName} is bringing your medicines."
                            : $"Collect from {pharmacyName} whenever you are free.",
                        Icon = status == OrderStatuses.OutForDelivery ? "bi-scooter" : "bi-bag-check",
                        Tone = "info",
                        AtUtc = lastTouched,
                        LinkUrl = $"/Order/Details/{order.Id}",
                        LinkLabel = "Track order",
                        NeedsAction = payingCash,
                    });
                }

                if (status == OrderStatuses.Cancelled)
                {
                    items.Add(new Models.ViewModels.NotificationItemViewModel
                    {
                        Title = $"Order #{order.OrderNumber} was cancelled",
                        Body = "Reserved stock went back on the shelf. Nothing was charged.",
                        Icon = "bi-slash-circle",
                        Tone = "warning",
                        AtUtc = lastTouched,
                        LinkUrl = $"/Order/Details/{order.Id}",
                        LinkLabel = "View order",
                    });
                }

                if (status == OrderStatuses.Completed)
                {
                    items.Add(new Models.ViewModels.NotificationItemViewModel
                    {
                        Title = $"Order #{order.OrderNumber} was delivered",
                        Body = $"Thanks for shopping at {pharmacyName}. The invoice is in your billing history.",
                        Icon = "bi-check2-circle",
                        Tone = "success",
                        AtUtc = lastTouched,
                        LinkUrl = $"/Order/Invoice/{order.Id}",
                        LinkLabel = "Download invoice",
                    });
                }
            }

            var feed = items
                .OrderByDescending(i => i.NeedsAction)
                .ThenByDescending(i => i.AtUtc)
                .Take(60)
                .ToList();

            return View(new Models.ViewModels.NotificationFeedViewModel { Items = feed });
        }

        private static bool IsDecided(string? status) =>
            string.Equals(status, "APPROVED", StringComparison.OrdinalIgnoreCase)
            || string.Equals(status, "REJECTED", StringComparison.OrdinalIgnoreCase);

        // GET: /Notification/ExpiredMedicines
        [HttpGet]
        [Authorize(Roles = "Pharmacy Manager,Manager,Pharmacist,Admin")]
        public async Task<IActionResult> ExpiredMedicines()
        {
            var pharmacyId = CurrentPharmacyId();
            if (pharmacyId == null)
            {
                return Forbid();
            }

            var today = DateTime.UtcNow.Date;
            var sixtyDays = today.AddDays(60);

            var rows = await _context.Batches
                .AsNoTracking()
                .Where(b => b.PharmacyId == pharmacyId
                            && b.Status == "ACTIVE"
                            && b.Quantity > 0
                            && b.ExpiryDate <= sixtyDays)
                .OrderBy(b => b.ExpiryDate)
                .Select(b => new
                {
                    b.Id,
                    b.BatchNumber,
                    b.Quantity,
                    b.ExpiryDate,
                    b.SellingPrice,
                    MedicineName = b.Medicine!.BrandName,
                    GenericName = b.Medicine.GenericName
                })
                .ToListAsync();

            var items = rows.Select(r =>
            {
                var daysRemaining = (r.ExpiryDate.Date - today).Days;
                var status = daysRemaining < 0 ? "EXPIRED"
                    : daysRemaining <= 30 ? "CRITICAL_30_DAYS"
                    : "WARNING_60_DAYS";

                return new Models.ViewModels.ExpiredBatchItemViewModel
                {
                    BatchId = r.Id.ToString(),
                    MedicineName = $"{r.MedicineName} ({r.GenericName})",
                    BatchNumber = r.BatchNumber,
                    AvailableQty = r.Quantity,
                    ExpiryDate = r.ExpiryDate,
                    DaysRemaining = daysRemaining,
                    ExpiryStatus = status,
                    UnitPrice = r.SellingPrice
                };
            }).ToList();

            var viewModel = new Models.ViewModels.ExpiredNotificationViewModel
            {
                TotalExpiredBatches = items.Count(i => i.ExpiryStatus == "EXPIRED"),
                ExpiringWithin30Days = items.Count(i => i.ExpiryStatus == "CRITICAL_30_DAYS"),
                ExpiringWithin60Days = items.Count(i => i.ExpiryStatus == "WARNING_60_DAYS"),
                FinancialValueAtRisk = items.Sum(i => i.AvailableQty * i.UnitPrice),
                BatchItems = items
            };

            return View(viewModel);
        }

        // POST: /Notification/DisposeBatches
        [HttpPost]
        [Authorize(Roles = "Pharmacy Manager,Manager,Pharmacist,Admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DisposeBatches([FromBody] DisposeBatchRequest request)
        {
            if (request == null || request.BatchIds == null || !request.BatchIds.Any())
            {
                return BadRequest(new { success = false, message = "No batches selected." });
            }

            if (string.IsNullOrWhiteSpace(request.Reason))
            {
                return BadRequest(new { success = false, message = "Disposal reason is required." });
            }

            var pharmacyId = CurrentPharmacyId();
            if (pharmacyId == null)
            {
                return Forbid();
            }

            var ids = request.BatchIds
                .Select(id => Guid.TryParse(id, out var parsed) ? parsed : Guid.Empty)
                .Where(id => id != Guid.Empty)
                .ToList();

            var batches = await _context.Batches
                .Where(b => ids.Contains(b.Id) && b.PharmacyId == pharmacyId)
                .ToListAsync();

            if (batches.Count == 0)
            {
                return BadRequest(new { success = false, message = "No writable batches found for this branch." });
            }

            var now = DateTime.UtcNow;
            foreach (var batch in batches)
            {
                batch.Quantity = 0;
                batch.RemainingQuantity = 0;
                batch.Status = "DISPOSED";
                batch.UpdatedAt = now;
            }

            await _context.SaveChangesAsync();

            return Ok(new
            {
                success = true,
                message = $"{batches.Count} batch(es) written off.",
                disposed = batches.Count
            });
        }

        // GET: /Notification/BranchAlerts - unresolved stock and expiry alerts for the branch
        [HttpGet]
        [HasPermission("inventory.view")]
        public async Task<IActionResult> BranchAlerts()
        {
            var pharmacyId = CurrentPharmacyId();
            if (pharmacyId == null)
            {
                return Forbid();
            }

            var rows = await _context.Notifications
                .AsNoTracking()
                .Where(n => n.PharmacyId == pharmacyId && !n.IsRead)
                .OrderByDescending(n => n.UrgencyLevel == "CRITICAL")
                .ThenByDescending(n => n.CreatedAt)
                .Take(200)
                .Select(n => new BranchAlertItemViewModel
                {
                    Id = n.Id,
                    Title = n.Title,
                    Message = n.Message,
                    UrgencyLevel = n.UrgencyLevel,
                    Type = n.Type,
                    BatchId = n.BatchId,
                    CreatedAtUtc = n.CreatedAt,
                    UpdatedAtUtc = n.UpdatedAt
                })
                .ToListAsync();

            var batchIds = rows.Where(r => r.BatchId.HasValue).Select(r => r.BatchId!.Value).Distinct().ToList();

            if (batchIds.Count > 0)
            {
                var numbers = await _context.Batches
                    .AsNoTracking()
                    .Where(b => batchIds.Contains(b.Id))
                    .Select(b => new { b.Id, b.BatchNumber })
                    .ToListAsync();

                var byId = numbers.ToDictionary(n => n.Id, n => n.BatchNumber);
                foreach (var row in rows.Where(r => r.BatchId.HasValue))
                {
                    row.BatchNumber = byId.TryGetValue(row.BatchId!.Value, out var number) ? number : null;
                }
            }

            var pharmacyName = await _context.Pharmacies
                .AsNoTracking()
                .Where(p => p.Id == pharmacyId)
                .Select(p => p.Name)
                .FirstOrDefaultAsync();

            return View(new BranchAlertFeedViewModel
            {
                PharmacyName = pharmacyName ?? "this branch",
                Items = rows,
                LastSweepUtc = rows.Count == 0
                    ? null
                    : rows.Max(r => r.UpdatedAtUtc ?? r.CreatedAtUtc)
            });
        }

        // POST: /Notification/AcknowledgeAlerts
        [HttpPost]
        [HasPermission("inventory.view")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AcknowledgeAlerts([FromBody] AcknowledgeAlertsRequest request)
        {
            var pharmacyId = CurrentPharmacyId();
            if (pharmacyId == null)
            {
                return Forbid();
            }

            if (request == null || request.Ids == null || request.Ids.Count == 0)
            {
                return BadRequest(new { success = false, message = "Select at least one alert to acknowledge." });
            }

            var now = DateTime.UtcNow;
            var affected = await _context.Notifications
                .Where(n => n.PharmacyId == pharmacyId && request.Ids.Contains(n.Id) && !n.IsRead)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(n => n.IsRead, true)
                    .SetProperty(n => n.UpdatedAt, now));

            return Ok(new
            {
                success = true,
                acknowledged = affected,
                message = affected == 1 ? "1 alert acknowledged." : $"{affected} alerts acknowledged."
            });
        }

        private Guid? CurrentPharmacyId()
        {
            var claim = User.FindFirst("PharmacyId")?.Value;
            return Guid.TryParse(claim, out var id) ? id : null;
        }
    }

    public class DisposeBatchRequest
    {
        public List<string> BatchIds { get; set; } = new();
        public string Reason { get; set; } = string.Empty;
    }

    public class AcknowledgeAlertsRequest
    {
        public List<int> Ids { get; set; } = new();
    }
}
