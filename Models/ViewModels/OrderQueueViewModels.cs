using System;
using System.Collections.Generic;
using System.Linq;

namespace MediGuard.Models.ViewModels
{
    /// <summary>
    /// Manager-facing fulfillment board: online (B2C) orders only.
    /// POS walk-in sales and Medi+ B2B orders never appear here.
    /// </summary>
    public class OrderQueueViewModel
    {
        /// <summary>Key of the tab currently selected (see OrderQueueTabs).</summary>
        public string Status { get; set; } = OrderQueueTabs.Open;

        public List<OrderQueueRowViewModel> Orders { get; set; } = new();

        /// <summary>Active riders of this branch, offered in the "assign deliveryman" dropdown.</summary>
        public List<QueueRiderOption> Riders { get; set; } = new();

        /// <summary>Tab key -> number of online orders in that bucket.</summary>
        public Dictionary<string, int> Counts { get; set; } = new();

        public int CountFor(string tab) => Counts.TryGetValue(tab, out var n) ? n : 0;

        public string TabClass(string tab) => string.Equals(Status, tab, StringComparison.OrdinalIgnoreCase)
            ? "nav-link active"
            : "nav-link";
    }

    public class OrderQueueRowViewModel
    {
        public Guid OrderId { get; set; }
        public string OrderNumber { get; set; } = string.Empty;
        public DateTime PlacedAtUtc { get; set; }

        public string CustomerName { get; set; } = string.Empty;
        public string? CustomerPhone { get; set; }

        /// <summary>"Napa 5 x +2 more" style summary of the line items.</summary>
        public string ItemsSummary { get; set; } = string.Empty;
        public int UnitCount { get; set; }

        public decimal TotalAmount { get; set; }
        public string PaymentStatus { get; set; } = string.Empty;
        public string PaymentMethod { get; set; } = string.Empty;

        /// <summary>Canonical order status (OrderStatuses.Normalize applied).</summary>
        public string Status { get; set; } = string.Empty;
        public string DeliveryStatus { get; set; } = OrderDeliveryStatuses.NotRequired;

        public bool IsHomeDelivery { get; set; }
        public string? ShippingAddress { get; set; }

        public bool RequiresPrescription { get; set; }
        public string? PrescriptionStatus { get; set; }
        public string? PrescriptionFileUrl { get; set; }

        public string? AssignedDeliverymanId { get; set; }
        public string RiderName { get; set; } = string.Empty;

        public string StatusLabel => OrderPresentation.ShortLabel(Status);
        public string StatusBadge => OrderPresentation.Badge(Status);
        public string PlacedText => OrderPresentation.TimeAgo(PlacedAtUtc);
        public bool IsPaid => string.Equals(PaymentStatus, "PAID", StringComparison.OrdinalIgnoreCase);
        public bool PayOnDelivery => !IsPaid
            && (string.Equals(PaymentMethod, "CASH", StringComparison.OrdinalIgnoreCase)
                || string.Equals(PaymentMethod, "COD", StringComparison.OrdinalIgnoreCase));

        /// <summary>Transitions the manager can trigger right now (value -> label).</summary>
        public List<(string Value, string Label)> AvailableActions { get; set; } = new();
        public bool CanAssignRider => IsHomeDelivery && Status != OrderStatuses.Cancelled && Status != OrderStatuses.Completed;
    }

    public class QueueRiderOption
    {
        public string Id { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
    }

    /// <summary>POST /Order/UpdateFulfillmentStatus payload.</summary>
    public class UpdateFulfillmentStatusDto
    {
        public Guid OrderId { get; set; }
        public string NewStatus { get; set; } = string.Empty;
    }

    /// <summary>POST /Delivery/Assign payload.</summary>
    public class AssignDeliveryDto
    {
        public Guid OrderId { get; set; }
        public string DeliverymanId { get; set; } = string.Empty;
    }

    /// <summary>
    /// Tab vocabulary of the manager queue. The URL-facing keys follow the task's
    /// status names; each maps onto the stored OrderStatuses vocabulary.
    /// </summary>
    public static class OrderQueueTabs
    {
        public const string Open = "OPEN";
        public const string Pending = "PENDING";
        public const string Preparing = "PREPARING";
        public const string ReadyForPickup = "READY_FOR_PICKUP";
        public const string InTransit = "IN_TRANSIT";
        public const string Completed = "COMPLETED";
        public const string Cancelled = "CANCELLED";
        public const string All = "ALL";

        public static readonly (string Key, string Label)[] Definitions =
        {
            (Open, "To work"),
            (Pending, "New"),
            (Preparing, "Preparing"),
            (ReadyForPickup, "Ready"),
            (InTransit, "On the way"),
            (Completed, "Completed"),
            (Cancelled, "Cancelled"),
            (All, "All"),
        };

        public static readonly IReadOnlyList<(string Key, string Label)> Tabs = Definitions;

        /// <summary>Any URL spelling the browser can hit, mapped to a canonical tab key.</summary>
        public static string Normalize(string? status)
        {
            if (string.IsNullOrWhiteSpace(status)) return Open;
            var key = status.Trim().ToUpperInvariant();
            return Definitions.Any(t => string.Equals(t.Key, key, StringComparison.OrdinalIgnoreCase))
                ? key
                : Open;
        }

        /// <summary>Stored OrderStatus values that belong in this tab's bucket.</summary>
        public static IReadOnlyList<string> StoredStatusesFor(string tab)
        {
            switch (Normalize(tab))
            {
                case Pending:
                    return Merge(OrderStatuses.MatchesFor(OrderStatuses.PendingApproval),
                                 OrderStatuses.MatchesFor(OrderStatuses.Approved));
                case Preparing:
                    // "Awaiting preparation" = everything not yet packed, matching the KPI count.
                    return Merge(OrderStatuses.MatchesFor(OrderStatuses.PendingApproval),
                                 OrderStatuses.MatchesFor(OrderStatuses.Approved),
                                 OrderStatuses.MatchesFor(OrderStatuses.InPreparation));
                case ReadyForPickup:
                    return OrderStatuses.MatchesFor(OrderStatuses.ReadyForPickup).ToList();
                case InTransit:
                    return OrderStatuses.MatchesFor(OrderStatuses.OutForDelivery).ToList();
                case Completed:
                    return OrderStatuses.MatchesFor(OrderStatuses.Completed).ToList();
                case Cancelled:
                    return OrderStatuses.MatchesFor(OrderStatuses.Cancelled).ToList();
                case All:
                    return Array.Empty<string>(); // empty bucket means "no filter"
                default:
                    return OrderStatuses.OpenStates;
            }
        }

        private static List<string> Merge(params IEnumerable<string>[] groups) =>
            groups.SelectMany(g => g).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }
}
