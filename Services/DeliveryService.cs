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
    public class DeliveryService : IDeliveryService
    {
        /// <summary>Statuses that still need the rider to do something.</summary>
        private static readonly string[] ActiveStatuses =
        {
            DeliveryStatuses.Pending, DeliveryStatuses.Assigned,
            DeliveryStatuses.PickedUp, DeliveryStatuses.InTransit
        };

        /// <summary>Payment methods where the rider carries the cash.</summary>
        private static readonly string[] CashMethods = { "CASH", "COD" };

        /// <summary>
        /// Legal forward moves: PENDING/ASSIGNED -> PICKED_UP -> IN_TRANSIT -> DONE.
        /// Cancelling is allowed from any still-open state.
        /// </summary>
        private static readonly Dictionary<string, string[]> AllowedTransitions =
            new(StringComparer.OrdinalIgnoreCase)
            {
                [DeliveryStatuses.PickedUp] = new[] { DeliveryStatuses.Pending, DeliveryStatuses.Assigned },
                [DeliveryStatuses.InTransit] = new[] { DeliveryStatuses.Pending, DeliveryStatuses.Assigned, DeliveryStatuses.PickedUp },
                [DeliveryStatuses.Done] = new[] { DeliveryStatuses.Pending, DeliveryStatuses.Assigned, DeliveryStatuses.PickedUp, DeliveryStatuses.InTransit },
                [DeliveryStatuses.Cancelled] = new[] { DeliveryStatuses.Pending, DeliveryStatuses.Assigned, DeliveryStatuses.PickedUp, DeliveryStatuses.InTransit }
            };

        private readonly ApplicationDbContext _context;

        public DeliveryService(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<IEnumerable<DeliveryDetailsDto>> GetDeliveriesForUserAsync(string deliverymanId, string statusFilter)
        {
            var bucket = (statusFilter?.Trim().ToUpperInvariant()) switch
            {
                "DONE" or "DELIVERED" or "COMPLETED" => "DONE",
                "CANCELLED" => "CANCELLED",
                _ => "PENDING"
            };

            // Match every stored spelling so legacy rows (COMPLETED / DELIVERED) still surface.
            var statuses = bucket switch
            {
                "DONE" => DeliveryStatuses.MatchesFor(DeliveryStatuses.Done).ToArray(),
                "CANCELLED" => new[] { DeliveryStatuses.Cancelled },
                _ => ActiveStatuses
            };

            var query = _context.Deliveries
                .AsNoTracking()
                .Include(d => d.Order)
                    .ThenInclude(o => o!.Customer)
                .Include(d => d.Order)
                    .ThenInclude(o => o!.Pharmacy)
                .Include(d => d.Order)
                    .ThenInclude(o => o!.OrderItems)
                        .ThenInclude(oi => oi.Medicine)
                .Where(d => d.DeliverymanId == deliverymanId && statuses.Contains(d.Status));

            var deliveries = await query
                .OrderBy(d => d.AssignedAt ?? d.CreatedAt)
                .ToListAsync();

            return deliveries.Select(MapToDto).ToList();
        }

        public async Task<RiderDashboardViewModel> GetRiderDashboardAsync(string deliverymanId)
        {
            var model = new RiderDashboardViewModel();

            var user = await _context.Users
                .AsNoTracking()
                .Include(u => u.Pharmacy)
                .FirstOrDefaultAsync(u => u.Id == deliverymanId);

            if (user == null)
            {
                return model;
            }

            model.FullName = string.IsNullOrWhiteSpace(user.FullName) ? "Rider" : user.FullName;
            model.Initials = BuildInitials(model.FullName);
            model.ProfilePhotoUrl = user.ProfilePhotoUrl;
            model.RoleName = string.IsNullOrWhiteSpace(user.Role) ? ApplicationRoles.Deliveryman : user.Role;
            model.Email = user.Email ?? user.UserName;
            model.PhoneNumber = user.PhoneNumber;
            model.MemberSince = user.CreatedAt;
            model.IsActive = user.IsActive;

            model.PharmacyName = user.Pharmacy?.Name;
            model.PharmacyAddress = user.Pharmacy?.Address;
            model.PharmacyCity = user.Pharmacy?.City;
            model.PharmacyLicense = user.Pharmacy?.LicenseNumber;

            var today = DateTime.UtcNow.Date;

            var rows = await _context.Deliveries
                .AsNoTracking()
                .Include(d => d.Order)
                .Where(d => d.DeliverymanId == deliverymanId)
                .Select(d => new
                {
                    d.Status,
                    d.CompletedAt,
                    d.Order!.TotalAmount,
                    d.Order.PaymentMethod,
                    d.Order.PaymentStatus
                })
                .ToListAsync();

            model.ActiveDispatches = rows.Count(r => IsActive(r.Status));
            model.InTransit = rows.Count(r => string.Equals(r.Status, DeliveryStatuses.InTransit, StringComparison.OrdinalIgnoreCase));
            model.CancelledTotal = rows.Count(r => string.Equals(r.Status, DeliveryStatuses.Cancelled, StringComparison.OrdinalIgnoreCase));

            var closedToday = rows
                .Where(r => IsDone(r.Status) && r.CompletedAt.HasValue && r.CompletedAt.Value.Date >= today)
                .ToList();

            model.CompletedToday = closedToday.Count;
            model.CollectedToday = closedToday.Sum(r => r.TotalAmount);

            model.CodHeld = rows
                .Where(r => IsActive(r.Status) && IsCash(r.PaymentMethod) && !IsPaid(r.PaymentStatus))
                .Sum(r => r.TotalAmount);

            return model;
        }

        public async Task<(bool Success, string Message)> UpdateDeliveryStatusAsync(string deliverymanId, UpdateDeliveryStatusDto dto)
        {
            if (dto == null)
            {
                return (false, "Invalid payload.");
            }

            var newStatus = dto.NewStatus?.Trim().ToUpperInvariant();

            if (string.IsNullOrEmpty(newStatus) || !AllowedTransitions.ContainsKey(newStatus))
            {
                return (false, "Status must be one of PICKED_UP, IN_TRANSIT, DONE or CANCELLED.");
            }

            // Require reason for cancellation
            if (string.Equals(newStatus, DeliveryStatuses.Cancelled, StringComparison.OrdinalIgnoreCase)
                && string.IsNullOrWhiteSpace(dto.CancellationReason))
            {
                return (false, "A reason is required when cancelling a delivery.");
            }

            // Retrieve delivery record belonging strictly to this deliveryman
            var delivery = await _context.Deliveries
                .Include(d => d.Order)
                .FirstOrDefaultAsync(d => d.Id == dto.DeliveryId && d.DeliverymanId == deliverymanId);

            if (delivery == null)
            {
                return (false, "Delivery record not found or access denied.");
            }

            // Guard against skipped or repeated steps (double-click, stale browser tab).
            if (!AllowedTransitions[newStatus].Contains(delivery.Status, StringComparer.OrdinalIgnoreCase))
            {
                return (false, $"A {delivery.Status} delivery cannot move to {newStatus}.");
            }

            var now = DateTime.UtcNow;
            delivery.Status = newStatus;
            delivery.UpdatedAt = now;

            switch (newStatus)
            {
                case DeliveryStatuses.PickedUp:
                    if (delivery.Order != null)
                    {
                        delivery.Order.DeliveryStatus = OrderDeliveryStatuses.PickedUp;
                        delivery.Order.UpdatedAt = now;
                    }
                    break;

                case DeliveryStatuses.InTransit:
                    if (delivery.Order != null)
                    {
                        delivery.Order.DeliveryStatus = OrderDeliveryStatuses.InTransit;
                        delivery.Order.UpdatedAt = now;
                    }
                    break;

                case DeliveryStatuses.Done:
                    delivery.CompletedAt = now;
                    delivery.CancellationReason = null;

                    if (delivery.Order != null)
                    {
                        delivery.Order.DeliveryStatus = OrderDeliveryStatuses.Delivered;
                        delivery.Order.OrderStatus = OrderStatuses.Completed;
                        delivery.Order.UpdatedAt = now;

                        // Cash-on-delivery money is collected at the door, so closing the
                        // delivery also settles the order. Card/online orders are untouched.
                        if (IsCash(delivery.Order.PaymentMethod) && !IsPaid(delivery.Order.PaymentStatus))
                        {
                            delivery.Order.PaymentStatus = "PAID";
                        }
                    }
                    break;

                case DeliveryStatuses.Cancelled:
                    delivery.CompletedAt = now;
                    delivery.CancellationReason = dto.CancellationReason?.Trim();

                    if (delivery.Order != null)
                    {
                        delivery.Order.DeliveryStatus = OrderDeliveryStatuses.Cancelled;
                        delivery.Order.OrderStatus = OrderStatuses.Cancelled;
                        delivery.Order.UpdatedAt = now;
                    }
                    break;
            }

            await _context.SaveChangesAsync();
            return (true, $"Delivery moved to {StepLabel(newStatus)}.");
        }

        // ---------------------------------------------------------------
        // Mapping helpers
        // ---------------------------------------------------------------

        private static DeliveryDetailsDto MapToDto(Delivery d)
        {
            var order = d.Order;

            var step = ResolveStep(d.Status);
            var (nextStatus, nextLabel) = ResolveNextStep(d.Status);

            var isCash = order != null && IsCash(order.PaymentMethod);
            var isUnpaid = order != null && !IsPaid(order.PaymentStatus);

            var assignedAt = d.AssignedAt ?? d.CreatedAt;

            return new DeliveryDetailsDto
            {
                Id = d.Id,
                DeliveryId = d.Id,
                OrderId = d.OrderId,

                OrderNumber = string.IsNullOrWhiteSpace(order?.OrderNumber)
                    ? d.OrderId.ToString()[..8].ToUpperInvariant()
                    : order!.OrderNumber,

                OrderType = order?.IsB2BOrder == true ? "B2B" : "B2C",
                Status = d.Status,
                DeliveryType = d.DeliveryType,
                CreatedAt = d.CreatedAt,
                AssignedAt = assignedAt,
                AssignedMinutesAgo = Math.Max(0, (int)(DateTime.UtcNow - assignedAt).TotalMinutes),
                CompletedAt = d.CompletedAt,
                CancellationReason = d.CancellationReason,
                TotalAmount = order?.TotalAmount ?? 0m,

                // Prefer the parcel's own recipient details; fall back to the order customer.
                RecipientName = FirstNonEmpty(d.RecipientName, order?.Customer?.FullName) ?? "N/A",
                RecipientPhone = FirstNonEmpty(d.RecipientPhone, order?.Customer?.PhoneNumber) ?? "N/A",

                ShippingAddress = FirstNonEmpty(d.DeliveryAddress, order?.ShippingAddress) ?? "Address not provided",

                PharmacyName = order?.Pharmacy?.Name,
                PharmacyAddress = order?.Pharmacy?.Address,
                PharmacyCity = order?.Pharmacy?.City,

                PaymentMethod = order?.PaymentMethod ?? string.Empty,
                PaymentStatus = order?.PaymentStatus ?? string.Empty,
                IsCashOnDelivery = isCash,
                AmountDue = isCash && isUnpaid ? order!.TotalAmount : 0m,

                Step = step,
                StepIndex = StepIndex(step),
                NextStatus = nextStatus,
                NextActionLabel = nextLabel,
                Notes = order?.Notes,

                Items = order?.OrderItems.Select(oi => new DeliveryOrderItemDto
                {
                    MedicineName = oi.Medicine?.BrandName ?? "Unknown Medicine",
                    Quantity = oi.Quantity,
                    UnitPrice = oi.UnitPrice
                }).ToList() ?? new List<DeliveryOrderItemDto>()
            };
        }

        private static string ResolveStep(string? status) => (status ?? string.Empty).ToUpperInvariant() switch
        {
            "PICKED_UP" => DeliveryStatuses.PickedUp,
            "IN_TRANSIT" => DeliveryStatuses.InTransit,
            "DONE" or "DELIVERED" or "COMPLETED" => "DELIVERED",
            "CANCELLED" => DeliveryStatuses.Cancelled,
            _ => "ASSIGNED"
        };

        private static int StepIndex(string step) => step switch
        {
            DeliveryStatuses.PickedUp => 2,
            DeliveryStatuses.InTransit => 3,
            "DELIVERED" => 4,
            _ => 1
        };

        private static (string? Status, string? Label) ResolveNextStep(string? status) => (status ?? string.Empty).ToUpperInvariant() switch
        {
            "PENDING" or "ASSIGNED" => (DeliveryStatuses.PickedUp, "Confirm pickup at pharmacy"),
            "PICKED_UP" => (DeliveryStatuses.InTransit, "Start delivery"),
            "IN_TRANSIT" => (DeliveryStatuses.Done, "Confirm delivery"),
            _ => (null, null)
        };

        private static string StepLabel(string status) => status.ToUpperInvariant() switch
        {
            DeliveryStatuses.PickedUp => "picked up",
            DeliveryStatuses.InTransit => "in transit",
            DeliveryStatuses.Done => "delivered",
            DeliveryStatuses.Cancelled => "cancelled",
            _ => status.ToLowerInvariant()
        };

        private static bool IsActive(string? status) =>
            status == null || ActiveStatuses.Contains(status, StringComparer.OrdinalIgnoreCase);

        private static bool IsDone(string? status) =>
            string.Equals(status, DeliveryStatuses.Done, StringComparison.OrdinalIgnoreCase)
            || string.Equals(status, "COMPLETED", StringComparison.OrdinalIgnoreCase)
            || string.Equals(status, "DELIVERED", StringComparison.OrdinalIgnoreCase);

        private static bool IsCash(string? method) =>
            !string.IsNullOrWhiteSpace(method) && CashMethods.Contains(method.Trim(), StringComparer.OrdinalIgnoreCase);

        private static bool IsPaid(string? paymentStatus) =>
            string.Equals(paymentStatus, "PAID", StringComparison.OrdinalIgnoreCase);

        private static string? FirstNonEmpty(params string?[] values) =>
            values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));

        private static string BuildInitials(string name)
        {
            var initials = string.Concat(name
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Take(2)
                .Select(p => char.ToUpperInvariant(p[0])));

            return string.IsNullOrEmpty(initials) ? "R" : initials;
        }
    }
}
