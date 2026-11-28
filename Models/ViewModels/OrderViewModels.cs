using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace MediGuard.Models.ViewModels
{
    /// <summary>Shared label/pill formatting for the customer order views.</summary>
    public static class OrderPresentation
    {
        public static string Label(string? status) => OrderStatuses.Normalize(status) switch
        {
            OrderStatuses.PendingApproval => "Waiting for prescription check",
            OrderStatuses.Approved => "Confirmed by pharmacy",
            OrderStatuses.InPreparation => "Preparing your medicines",
            OrderStatuses.ReadyForPickup => "Ready for pickup",
            OrderStatuses.OutForDelivery => "Out for delivery",
            OrderStatuses.Completed => "Delivered",
            OrderStatuses.Cancelled => "Cancelled",
            _ => OrderStatuses.Normalize(status),
        };

        public static string Badge(string? status) => OrderStatuses.Normalize(status) switch
        {
            OrderStatuses.PendingApproval => "text-bg-warning",
            OrderStatuses.Approved => "text-bg-info",
            OrderStatuses.InPreparation => "text-bg-primary",
            OrderStatuses.ReadyForPickup => "text-bg-success",
            OrderStatuses.OutForDelivery => "text-bg-primary",
            OrderStatuses.Completed => "text-bg-success",
            OrderStatuses.Cancelled => "text-bg-secondary",
            _ => "text-bg-secondary",
        };

        public static string ShortLabel(string? status) => OrderStatuses.Normalize(status) switch
        {
            OrderStatuses.PendingApproval => "Under review",
            OrderStatuses.Approved => "Confirmed",
            OrderStatuses.InPreparation => "Preparing",
            OrderStatuses.ReadyForPickup => "Ready",
            OrderStatuses.OutForDelivery => "On the way",
            OrderStatuses.Completed => "Delivered",
            OrderStatuses.Cancelled => "Cancelled",
            _ => OrderStatuses.Normalize(status),
        };

        public static bool IsOpen(string? status)
        {
            var normalized = OrderStatuses.Normalize(status);
            return normalized != OrderStatuses.Completed && normalized != OrderStatuses.Cancelled;
        }

        public static string PaymentLabel(string? method) => method?.Trim().ToUpperInvariant() switch
        {
            "CASH" => "Cash on delivery",
            "CARD" => "Card payment",
            "ONLINE" => "Mobile wallet / online",
            "PAID" => "Paid",
            _ => string.IsNullOrWhiteSpace(method) ? "Not recorded" : method.Trim(),
        };

        public static string Money(decimal amount) =>
            "৳ " + amount.ToString("N2", CultureInfo.InvariantCulture);

        public static string TimeAgo(DateTime utc)
        {
            var span = DateTime.UtcNow - utc;

            if (span.TotalMinutes < 1) return "just now";
            if (span.TotalHours < 1) return $"{(int)span.TotalMinutes} min ago";
            if (span.TotalDays < 1) return $"{(int)span.TotalHours} h ago";
            if (span.TotalDays < 30) return $"{(int)span.TotalDays} d ago";

            return utc.ToLocalTime().ToString("dd MMM yyyy");
        }

        public static string Stamp(DateTime utc) => utc.ToLocalTime().ToString("dd MMM yyyy, hh:mm tt");
    }

    public class OrderListViewModel
    {
        public string Filter { get; set; } = "active";
        public List<OrderListItemViewModel> Orders { get; set; } = new();

        public int ActiveCount { get; set; }
        public int CompletedCount { get; set; }
        public int CancelledCount { get; set; }

        public string TabClass(string tab) => string.Equals(Filter, tab, StringComparison.OrdinalIgnoreCase)
            ? "nav-link active"
            : "nav-link";
    }

    public class OrderListItemViewModel
    {
        public Guid OrderId { get; set; }
        public string OrderNumber { get; set; } = string.Empty;
        public DateTime PlacedAtUtc { get; set; }
        public string PharmacyName { get; set; } = string.Empty;
        public string? FirstItemName { get; set; }
        public int ItemCount { get; set; }
        public decimal TotalAmount { get; set; }
        public string Status { get; set; } = string.Empty;
        public string PaymentStatus { get; set; } = string.Empty;
        public string PaymentMethod { get; set; } = string.Empty;
        public string DeliveryStatus { get; set; } = string.Empty;
        public bool RequiresPrescription { get; set; }

        public string StatusLabel => OrderPresentation.ShortLabel(Status);
        public string StatusBadge => OrderPresentation.Badge(Status);
        public string PlacedText => OrderPresentation.TimeAgo(PlacedAtUtc);
        public bool CanCancel => OrderPresentation.IsOpen(Status)
            && OrderStatuses.Normalize(Status) is OrderStatuses.PendingApproval or OrderStatuses.Approved;
        public bool IsPaid => string.Equals(PaymentStatus, "PAID", StringComparison.OrdinalIgnoreCase);
        public bool PayOnDelivery => string.Equals(PaymentMethod, "CASH", StringComparison.OrdinalIgnoreCase) && !IsPaid;
    }

    public class OrderStepViewModel
    {
        public string Title { get; set; } = string.Empty;
        public string Caption { get; set; } = string.Empty;
        public bool Done { get; set; }
        public bool Current { get; set; }
        public string? TimeText { get; set; }
    }

    public class OrderLineItemViewModel
    {
        public string MedicineName { get; set; } = string.Empty;
        public string? GenericName { get; set; }
        public string? Unit { get; set; }
        public string BatchNumber { get; set; } = string.Empty;
        public int Quantity { get; set; }
        public decimal UnitPrice { get; set; }
        public decimal LineTotal { get; set; }
        public bool RequiresPrescription { get; set; }
    }

    public class OrderTrackingViewModel
    {
        public Guid OrderId { get; set; }
        public string OrderNumber { get; set; } = string.Empty;
        public DateTime PlacedAtUtc { get; set; }
        public string Status { get; set; } = string.Empty;
        public string PharmacyName { get; set; } = string.Empty;
        public string? PharmacyAddress { get; set; }
        public string? PharmacyPhone { get; set; }
        public string? PharmacyLicense { get; set; }

        public List<OrderLineItemViewModel> Items { get; set; } = new();
        public decimal Subtotal { get; set; }
        public decimal DeliveryFee { get; set; }
        public decimal TotalAmount { get; set; }
        public string PaymentStatus { get; set; } = string.Empty;
        public string PaymentMethod { get; set; } = string.Empty;
        public string? TransactionReference { get; set; }

        public bool IsHomeDelivery { get; set; }
        public string? ShippingAddress { get; set; }
        public string? Instructions { get; set; }

        public string RiderName { get; set; } = string.Empty;
        public string? RiderPhone { get; set; }
        public string? RiderPhotoUrl { get; set; }
        public string DeliveryStatus { get; set; } = string.Empty;
        public string? RiderAssignedText { get; set; }
        public string? RecipientPhone { get; set; }

        public bool RequiresPrescription { get; set; }
        public string? PrescriptionStatus { get; set; }
        public string? PrescriptionNote { get; set; }
        public string? PrescriptionFileUrl { get; set; }

        public List<OrderStepViewModel> Steps { get; set; } = new();

        public string StatusLabel => OrderPresentation.Label(Status);
        public string StatusBadge => OrderPresentation.Badge(Status);
        public string PlacedText => OrderPresentation.Stamp(PlacedAtUtc);
        public bool IsPaid => string.Equals(PaymentStatus, "PAID", StringComparison.OrdinalIgnoreCase);
        public bool PayOnDelivery => string.Equals(PaymentMethod, "CASH", StringComparison.OrdinalIgnoreCase) && !IsPaid;
        public bool CanCancel => OrderStatuses.Normalize(Status)
            is OrderStatuses.PendingApproval or OrderStatuses.Approved;
        public bool IsCancelled => OrderStatuses.Normalize(Status) == OrderStatuses.Cancelled;
        public bool HasRider => !string.IsNullOrWhiteSpace(RiderName);
    }

    public class OrderInvoiceViewModel
    {
        public Guid OrderId { get; set; }
        public string OrderNumber { get; set; } = string.Empty;
        public DateTime PlacedAtUtc { get; set; }
        public string CustomerName { get; set; } = string.Empty;
        public string? CustomerPhone { get; set; }
        public string? CustomerEmail { get; set; }
        public string? ShippingAddress { get; set; }

        public string PharmacyName { get; set; } = string.Empty;
        public string? PharmacyAddress { get; set; }
        public string? PharmacyLicense { get; set; }

        public List<OrderLineItemViewModel> Items { get; set; } = new();
        public decimal Subtotal { get; set; }
        public decimal DeliveryFee { get; set; }
        public decimal TotalAmount { get; set; }
        public string PaymentStatus { get; set; } = string.Empty;
        public string PaymentMethod { get; set; } = string.Empty;
        public string? TransactionReference { get; set; }

        public string PlacedText => OrderPresentation.Stamp(PlacedAtUtc);
    }
}
