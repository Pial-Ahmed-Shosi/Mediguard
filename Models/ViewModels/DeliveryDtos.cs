using System;
using System.Collections.Generic;

namespace MediGuard.Models.ViewModels
{
    /// <summary>
    /// One dispatch card on the rider portal. Everything the card renders is pre-computed
    /// here so the view and the JSON client never have to reach back into the order graph.
    /// </summary>
    public class DeliveryDetailsDto
    {
        public Guid Id { get; set; }
        public Guid DeliveryId { get; set; }
        public Guid OrderId { get; set; }

        /// <summary>Human order number, e.g. MG-DEMO-1002.</summary>
        public string OrderNumber { get; set; } = string.Empty;

        public string OrderType { get; set; } = "B2C"; // B2C or B2B
        public string Status { get; set; } = string.Empty;
        public string DeliveryType { get; set; } = "STANDARD";
        public string? ShippingAddress { get; set; }
        public DateTime? CompletedAt { get; set; }
        public string? CancellationReason { get; set; }
        public decimal TotalAmount { get; set; }
        public DateTime CreatedAt { get; set; }

        /// <summary>When the branch handed the parcel to this rider.</summary>
        public DateTime? AssignedAt { get; set; }

        /// <summary>Whole minutes between <see cref="AssignedAt"/> and now; null when unknown.</summary>
        public int? AssignedMinutesAgo { get; set; }

        // ---------- Recipient ----------
        public string RecipientName { get; set; } = string.Empty;
        public string RecipientPhone { get; set; } = string.Empty;

        // ---------- Pickup branch ----------
        public string? PharmacyName { get; set; }
        public string? PharmacyAddress { get; set; }
        public string? PharmacyCity { get; set; }

        // ---------- Payment / cash on delivery ----------
        public string PaymentMethod { get; set; } = string.Empty;
        public string PaymentStatus { get; set; } = string.Empty;

        /// <summary>True when the rider is the one collecting money at the door.</summary>
        public bool IsCashOnDelivery { get; set; }

        /// <summary>Cash the rider still has to collect for this order (0 when already settled).</summary>
        public decimal AmountDue { get; set; }

        // ---------- Workflow ----------
        /// <summary>ASSIGNED | PICKED_UP | IN_TRANSIT | DELIVERED | CANCELLED.</summary>
        public string Step { get; set; } = "ASSIGNED";

        /// <summary>1-based position of <see cref="Step"/> on the four-step progress rail.</summary>
        public int StepIndex { get; set; } = 1;

        /// <summary>Status the primary button advances to, or null when the card is closed.</summary>
        public string? NextStatus { get; set; }

        /// <summary>Label for the primary button, or null when there is nothing left to do.</summary>
        public string? NextActionLabel { get; set; }

        public string? Notes { get; set; }

        // ---------- Order items ----------
        public List<DeliveryOrderItemDto> Items { get; set; } = new();
    }

    public class DeliveryOrderItemDto
    {
        public string MedicineName { get; set; } = string.Empty;
        public int Quantity { get; set; }
        public decimal UnitPrice { get; set; }
    }

    public class UpdateDeliveryStatusDto
    {
        public Guid DeliveryId { get; set; }

        /// <summary>PICKED_UP, IN_TRANSIT, DONE or CANCELLED.</summary>
        public string NewStatus { get; set; } = string.Empty;

        public string? CancellationReason { get; set; }
    }

    /// <summary>Header and counter block for the rider portal (hero card + KPI strip).</summary>
    public class RiderDashboardViewModel
    {
        public string FullName { get; set; } = string.Empty;
        public string Initials { get; set; } = "R";
        public string? ProfilePhotoUrl { get; set; }
        public string RoleName { get; set; } = "Deliveryman";

        public string? Email { get; set; }
        public string? PhoneNumber { get; set; }
        public DateTime MemberSince { get; set; }
        public bool IsActive { get; set; } = true;

        // ---------- Assigned branch ----------
        public string? PharmacyName { get; set; }
        public string? PharmacyAddress { get; set; }
        public string? PharmacyCity { get; set; }
        public string? PharmacyLicense { get; set; }

        // ---------- Counters ----------
        public int ActiveDispatches { get; set; }
        public int CompletedToday { get; set; }
        public int InTransit { get; set; }
        public int CancelledTotal { get; set; }

        /// <summary>Cash the rider is currently carrying for undelivered COD orders.</summary>
        public decimal CodHeld { get; set; }

        /// <summary>Value of everything this rider closed today.</summary>
        public decimal CollectedToday { get; set; }
    }
}
