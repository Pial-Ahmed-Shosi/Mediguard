using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using MediGuard.Data;
using MediGuard.Models;
using MediGuard.Models.ViewModels;

namespace MediGuard.Services
{
    public class DashboardService : IDashboardService
    {
        private readonly ApplicationDbContext _context;
        private readonly IMemoryCache _cache;
        private readonly ILogger<DashboardService> _logger;

        private static readonly TimeSpan CacheLifetime = TimeSpan.FromSeconds(30);
        private const int ExpiryWarningWindowDays = 30;

        public DashboardService(
            ApplicationDbContext context,
            IMemoryCache cache,
            ILogger<DashboardService> logger)
        {
            _context = context;
            _cache = cache;
            _logger = logger;
        }

        public async Task<DashboardSummaryViewModel> GetDashboardDataAsync(
            string userId, Guid? pharmacyId, string role)
        {
            string cacheKey = $"dashboard_{pharmacyId}_{userId}";

            if (_cache.TryGetValue(cacheKey, out DashboardSummaryViewModel? cached) && cached != null)
            {
                return cached;
            }

            var canonicalRole = ApplicationRoles.Normalize(role) ?? ApplicationRoles.Customer;
            var user = await _context.Users
                .AsNoTracking()
                .Include(u => u.Pharmacy)
                .FirstOrDefaultAsync(u => u.Id == userId);

            var model = new DashboardSummaryViewModel
            {
                FullName = string.IsNullOrWhiteSpace(user?.FullName)
                    ? (user?.UserName ?? userId)
                    : user!.FullName!,
                RoleName = canonicalRole,
                PharmacyId = pharmacyId,
                ProfilePhotoUrl = user?.ProfilePhotoUrl,
                PharmacyName = user?.Pharmacy?.Name ?? (pharmacyId.HasValue ? "Unassigned branch" : "MediGuard"),
                IsBranchScoped = pharmacyId.HasValue
            };

            model.Kpis = canonicalRole switch
            {
                ApplicationRoles.Deliveryman => await BuildRiderKpisAsync(userId),
                ApplicationRoles.Customer => await BuildCustomerKpisAsync(userId),
                ApplicationRoles.Admin => await BuildAdminKpisAsync(),
                _ => pharmacyId.HasValue
                    ? await BuildBranchKpisAsync(canonicalRole, pharmacyId.Value)
                    : new List<DashboardKpi>(),
            };

            _cache.Set(cacheKey, model, new MemoryCacheEntryOptions()
                .SetAbsoluteExpiration(CacheLifetime));

            return model;
        }

        public void InvalidateDashboardCache(string userId, Guid? pharmacyId)
        {
            _cache.Remove($"dashboard_{pharmacyId}_{userId}");
        }

        // ---------------------------------------------------------------
        // Branch staff (Pharmacy Manager / Pharmacist / Cashier)
        // ---------------------------------------------------------------
        private async Task<IReadOnlyList<DashboardKpi>> BuildBranchKpisAsync(string role, Guid pharmacyId)
        {
            var today = DateTime.UtcNow.Date;
            var expiryCutoff = today.AddDays(ExpiryWarningWindowDays);
            var openOrderStatuses = OrderStatuses.OpenStates.ToArray();

            var orders = _context.Orders.AsNoTracking().Where(o => o.PharmacyId == pharmacyId);
            var batches = _context.Batches.AsNoTracking()
                .Where(b => b.PharmacyId == pharmacyId && b.Status == "ACTIVE");

            var collectedToday = await _context.Orders
                .AsNoTracking()
                .Where(o => o.PharmacyId == pharmacyId
                            && o.OrderStatus == OrderStatuses.Completed
                            && o.PaymentStatus == "PAID"
                            && (o.UpdatedAt ?? o.CreatedAt) >= today)
                .SumAsync(o => (decimal?)o.TotalAmount) ?? 0m;

            var pendingOrders = await orders
                .CountAsync(o => o.OrderStatus == null || openOrderStatuses.Contains(o.OrderStatus));

            var awaitingPreparation = await orders
                .CountAsync(o => o.OrderStatus == OrderStatuses.PendingApproval
                              || o.OrderStatus == OrderStatuses.Approved
                              || o.OrderStatus == OrderStatuses.InPreparation);

            var readyForPickup = await orders
                .CountAsync(o => o.OrderStatus == OrderStatuses.ReadyForPickup);

            var lowStock = await batches.CountAsync(b =>
                (b.RemainingQuantity > 0 ? b.RemainingQuantity : b.Quantity)
                <= (b.LowStockThreshold > 0 ? b.LowStockThreshold : 10));
            var outOfStock = await batches.CountAsync(b =>
                (b.RemainingQuantity > 0 ? b.RemainingQuantity : b.Quantity) <= 0);
            var expiringSoon = await batches
                .CountAsync(b => b.ExpiryDate <= expiryCutoff && b.ExpiryDate >= today);

            var pendingPrescriptions = await _context.Prescriptions
                .AsNoTracking()
                .CountAsync(p => p.PharmacyId == pharmacyId && p.Status == "PENDING");

            var openDeliveries = await _context.Deliveries
                .AsNoTracking()
                .CountAsync(d => d.PharmacyId == pharmacyId
                    && d.Status != DeliveryStatuses.Done
                    && d.Status != DeliveryStatuses.Cancelled);

            var activeRiders = await _context.Users
                .AsNoTracking()
                .CountAsync(u => u.PharmacyId == pharmacyId
                    && u.IsActive
                    && (u.Role == ApplicationRoles.Deliveryman || u.Role == "Rider"));

            var kpis = new List<DashboardKpi>
            {
                new()
                {
                    Label = "Collected today",
                    Value = DashboardKpi.Bdt(collectedToday),
                    Icon = "bi-cash-stack",
                    Tone = "success",
                    Url = "/Audit"
                },
                new()
                {
                    Label = "Orders to work",
                    Value = pendingOrders.ToString(),
                    Icon = "bi-bag-check",
                    Tone = pendingOrders > 0 ? "warning" : "neutral",
                    Url = "/POS"
                },
                new()
                {
                    Label = "Awaiting preparation",
                    Value = awaitingPreparation.ToString(),
                    Icon = "bi-hourglass-split",
                    Tone = "neutral",
                    Url = "/POS"
                },
                new()
                {
                    Label = "Ready for pickup",
                    Value = readyForPickup.ToString(),
                    Icon = "bi-bag",
                    Tone = "neutral",
                    Url = "/POS"
                },
                new()
                {
                    Label = "Pending prescriptions",
                    Value = pendingPrescriptions.ToString(),
                    Icon = "bi-file-earmark-medical",
                    Tone = pendingPrescriptions > 0 ? "warning" : "neutral",
                    Url = "/Prescription/PendingQueue"
                },
                new()
                {
                    Label = "Low stock batches",
                    Value = lowStock.ToString(),
                    Icon = "bi-exclamation-triangle",
                    Tone = lowStock > 0 ? "danger" : "neutral",
                    Url = "/Inventory"
                },
                new()
                {
                    Label = "Out of stock",
                    Value = outOfStock.ToString(),
                    Icon = "bi-x-circle",
                    Tone = outOfStock > 0 ? "danger" : "neutral",
                    Url = "/Inventory"
                },
                new()
                {
                    Label = $"Expiring in {ExpiryWarningWindowDays} days",
                    Value = expiringSoon.ToString(),
                    Icon = "bi-calendar-x",
                    Tone = expiringSoon > 0 ? "warning" : "neutral",
                    Url = "/Notification/ExpiredMedicines"
                },
                new()
                {
                    Label = "Open deliveries",
                    Value = openDeliveries.ToString(),
                    Icon = "bi-truck",
                    Tone = "neutral",
                    Url = "/POS"
                },
                new()
                {
                    Label = "Active riders",
                    Value = activeRiders.ToString(),
                    Icon = "bi-person-vcard",
                    Tone = "neutral",
                    Url = "/User"
                }
            };

            // Cashiers only own the counter; pharmacists only own stock and prescriptions.
            if (role == ApplicationRoles.Cashier)
            {
                return kpis.Where(k => k.Label is "Collected today" or "Orders to work" or "Ready for pickup").ToList();
            }

            if (role == ApplicationRoles.Pharmacist)
            {
                return kpis.Where(k => k.Label is "Pending prescriptions" or "Low stock batches"
                    or "Out of stock" or "Expiring in 30 days" or "Awaiting preparation").ToList();
            }

            return kpis;
        }

        // ---------------------------------------------------------------
        // Delivery rider
        // ---------------------------------------------------------------
        private async Task<IReadOnlyList<DashboardKpi>> BuildRiderKpisAsync(string userId)
        {
            var today = DateTime.UtcNow.Date;
            var activeStatuses = new[]
            {
                DeliveryStatuses.Pending, DeliveryStatuses.Assigned,
                DeliveryStatuses.PickedUp, DeliveryStatuses.InTransit
            };

            var deliveries = _context.Deliveries.AsNoTracking().Where(d => d.DeliverymanId == userId);

            var assigned = await deliveries
                .CountAsync(d => d.Status == null || activeStatuses.Contains(d.Status));

            var inTransit = await deliveries.CountAsync(d => d.Status == DeliveryStatuses.InTransit);

            var completedToday = await deliveries
                .CountAsync(d => d.Status == DeliveryStatuses.Done && d.CompletedAt >= today);

            var cancelled = await deliveries.CountAsync(d => d.Status == DeliveryStatuses.Cancelled);

            var deliveredValueToday = await _context.Deliveries
                .AsNoTracking()
                .Where(d => d.DeliverymanId == userId
                            && d.Status == DeliveryStatuses.Done
                            && d.CompletedAt >= today
                            && d.Order != null)
                .SumAsync(d => (decimal?)d.Order!.TotalAmount) ?? 0m;

            return new List<DashboardKpi>
            {
                new()
                {
                    Label = "Assigned tasks",
                    Value = assigned.ToString(),
                    Icon = "bi-list-checks",
                    Tone = assigned > 0 ? "warning" : "neutral",
                    Url = "/Deliveryman"
                },
                new()
                {
                    Label = "In transit",
                    Value = inTransit.ToString(),
                    Icon = "bi-truck",
                    Tone = "neutral",
                    Url = "/Deliveryman"
                },
                new()
                {
                    Label = "Delivered today",
                    Value = completedToday.ToString(),
                    Icon = "bi-check2-circle",
                    Tone = "success",
                    Url = "/Deliveryman"
                },
                new()
                {
                    Label = "Delivered value today",
                    Value = DashboardKpi.Bdt(deliveredValueToday),
                    Icon = "bi-cash-stack",
                    Tone = "success"
                },
                new()
                {
                    Label = "Cancelled",
                    Value = cancelled.ToString(),
                    Icon = "bi-x-circle",
                    Tone = cancelled > 0 ? "danger" : "neutral"
                }
            };
        }

        // ---------------------------------------------------------------
        // Customer
        // ---------------------------------------------------------------
        private async Task<IReadOnlyList<DashboardKpi>> BuildCustomerKpisAsync(string userId)
        {
            var openStatuses = OrderStatuses.OpenStates.ToArray();
            var inTransitStatuses = OrderDeliveryStatuses.MatchesFor(OrderDeliveryStatuses.InTransit).ToArray();
            var readyStatuses = new[] { OrderStatuses.ReadyForPickup, OrderDeliveryStatuses.Delivered };

            var myOrders = _context.Orders
                .AsNoTracking()
                .Where(o => o.CustomerId == userId || o.UserId == userId);

            var activeOrders = await myOrders
                .CountAsync(o => o.OrderStatus == null || openStatuses.Contains(o.OrderStatus));

            var inTransit = await myOrders
                .CountAsync(o => inTransitStatuses.Contains(o.DeliveryStatus));

            var completed = await myOrders
                .CountAsync(o => o.OrderStatus == OrderStatuses.Completed
                              || readyStatuses.Contains(o.DeliveryStatus));

            var pendingPrescriptions = await _context.Prescriptions
                .AsNoTracking()
                .CountAsync(p => (p.CustomerId == userId || p.Order!.CustomerId == userId)
                    && p.Status == "PENDING");

            var totalSpent = await _context.Orders
                .AsNoTracking()
                .Where(o => (o.CustomerId == userId || o.UserId == userId) && o.PaymentStatus == "PAID")
                .SumAsync(o => (decimal?)o.TotalAmount) ?? 0m;

            return new List<DashboardKpi>
            {
                new()
                {
                    Label = "Active orders",
                    Value = activeOrders.ToString(),
                    Icon = "bi-bag-check",
                    Tone = activeOrders > 0 ? "warning" : "neutral",
                    Url = "/Order"
                },
                new()
                {
                    Label = "Out for delivery",
                    Value = inTransit.ToString(),
                    Icon = "bi-truck",
                    Tone = "neutral",
                    Url = "/Order"
                },
                new()
                {
                    Label = "Completed orders",
                    Value = completed.ToString(),
                    Icon = "bi-check2-circle",
                    Tone = "success",
                    Url = "/Order"
                },
                new()
                {
                    Label = "Prescriptions under review",
                    Value = pendingPrescriptions.ToString(),
                    Icon = "bi-file-earmark-medical",
                    Tone = pendingPrescriptions > 0 ? "warning" : "neutral",
                    Url = "/Prescription/Upload"
                },
                new()
                {
                    Label = "Lifetime spend",
                    Value = DashboardKpi.Bdt(totalSpent),
                    Icon = "bi-wallet2",
                    Tone = "neutral"
                }
            };
        }

        // ---------------------------------------------------------------
        // Platform admin
        // ---------------------------------------------------------------
        private async Task<IReadOnlyList<DashboardKpi>> BuildAdminKpisAsync()
        {
            var today = DateTime.UtcNow.Date;
            var openStatuses = OrderStatuses.OpenStates.ToArray();

            var ordersToday = await _context.Orders
                .AsNoTracking()
                .CountAsync(o => o.CreatedAt >= today);

            var revenue = await _context.Orders
                .AsNoTracking()
                .Where(o => o.PaymentStatus == "PAID")
                .SumAsync(o => (decimal?)o.TotalAmount) ?? 0m;

            var openOrders = await _context.Orders
                .AsNoTracking()
                .CountAsync(o => o.OrderStatus == null || openStatuses.Contains(o.OrderStatus));

            var pendingPrescriptions = await _context.Prescriptions
                .AsNoTracking()
                .CountAsync(p => p.Status == "PENDING");

            var openDeliveries = await _context.Deliveries
                .AsNoTracking()
                .CountAsync(d => d.Status != DeliveryStatuses.Done && d.Status != DeliveryStatuses.Cancelled);

            var pharmacies = await _context.Pharmacies.AsNoTracking().CountAsync();
            var users = await _context.Users.AsNoTracking().CountAsync();
            var activeUsers = await _context.Users.AsNoTracking().CountAsync(u => u.IsActive);
            var auditEventsToday = await _context.AuditLogs
                .AsNoTracking()
                .CountAsync(a => a.Timestamp >= today);

            return new List<DashboardKpi>
            {
                new()
                {
                    Label = "Pharmacies",
                    Value = pharmacies.ToString(),
                    Icon = "bi-buildings",
                    Tone = "neutral",
                    Url = "/Admin"
                },
                new()
                {
                    Label = "Users",
                    Value = $"{activeUsers}/{users}",
                    Icon = "bi-people",
                    Tone = "neutral",
                    Url = "/User"
                },
                new()
                {
                    Label = "Orders today",
                    Value = ordersToday.ToString(),
                    Icon = "bi-bag",
                    Tone = "neutral",
                    Url = "/POS"
                },
                new()
                {
                    Label = "Platform revenue",
                    Value = DashboardKpi.Bdt(revenue),
                    Icon = "bi-cash-stack",
                    Tone = "success"
                },
                new()
                {
                    Label = "Open orders",
                    Value = openOrders.ToString(),
                    Icon = "bi-hourglass-split",
                    Tone = openOrders > 0 ? "warning" : "neutral"
                },
                new()
                {
                    Label = "Prescriptions awaiting review",
                    Value = pendingPrescriptions.ToString(),
                    Icon = "bi-file-earmark-medical",
                    Tone = pendingPrescriptions > 0 ? "warning" : "neutral",
                    Url = "/Prescription/PendingQueue"
                },
                new()
                {
                    Label = "Open deliveries",
                    Value = openDeliveries.ToString(),
                    Icon = "bi-truck",
                    Tone = "neutral",
                    Url = "/Deliveryman"
                },
                new()
                {
                    Label = "Audit events today",
                    Value = auditEventsToday.ToString(),
                    Icon = "bi-shield-check",
                    Tone = "neutral",
                    Url = "/Audit"
                }
            };
        }

        public async Task<ExpiryAlertsViewModel> GetExpiryAndShortageAlertsAsync(Guid pharmacyId)
        {
            var today = DateTime.UtcNow.Date;
            var thirtyDaysFromNow = today.AddDays(30);

            // Mirrors /Inventory: batches sell from RemainingQuantity, and an unset
            // threshold falls back to the branch default of 10 units.
            var activeBatches = _context.Batches
                .AsNoTracking()
                .Where(b => b.PharmacyId == pharmacyId && b.Status == "ACTIVE")
                .Select(b => new
                {
                    b.Id,
                    b.BatchNumber,
                    MedicineName = b.Medicine!.BrandName,
                    Remaining = b.RemainingQuantity > 0 ? b.RemainingQuantity : b.Quantity,
                    Threshold = b.LowStockThreshold > 0 ? b.LowStockThreshold : 10,
                    b.ExpiryDate
                });

            var criticalExpiries = await activeBatches
                .Where(b => b.Remaining > 0 && b.ExpiryDate <= thirtyDaysFromNow)
                .OrderBy(b => b.ExpiryDate)
                .Take(5)
                .Select(b => new ExpiryAlertItemDto
                {
                    BatchId = b.Id,
                    BatchNumber = b.BatchNumber,
                    MedicineName = b.MedicineName,
                    ExpiryDate = b.ExpiryDate,
                    DaysLeft = (b.ExpiryDate.Date - today).Days,
                    Quantity = b.Remaining
                })
                .ToListAsync();

            var stockShortages = await activeBatches
                .Where(b => b.Remaining <= b.Threshold)
                .OrderBy(b => b.Remaining)
                .Take(5)
                .Select(b => new StockShortageItemDto
                {
                    BatchId = b.Id,
                    BatchNumber = b.BatchNumber,
                    MedicineName = b.MedicineName,
                    Quantity = b.Remaining,
                    Threshold = b.Threshold
                })
                .ToListAsync();

            return new ExpiryAlertsViewModel
            {
                CriticalExpiries = criticalExpiries,
                StockShortages = stockShortages
            };
        }
    }
}
