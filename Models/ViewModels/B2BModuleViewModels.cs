using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;

namespace MediGuard.Models.ViewModels
{
    /// <summary>Manager-facing page: B2B application status plus issued API-key metadata.</summary>
    public class B2BSettingsViewModel
    {
        public Guid PharmacyId { get; set; }
        public string PharmacyName { get; set; } = string.Empty;
        public string B2BStatus { get; set; } = "NONE";
        public bool IsB2BRequested { get; set; }
        public bool IsB2BEnabled { get; set; }
        public string? BusinessRegistrationNumber { get; set; }
        public string? LicenseNumber { get; set; }
        public string? WebhookUrl { get; set; }

        /// <summary>Displayed after approval/regeneration. Only shown once, then cleared.</summary>
        public string? NewlyGeneratedRawKey { get; set; }

        /// <summary>One-page flash messages carried via TempData.</summary>
        public string? B2BNotice { get; set; }
        public string? B2BError { get; set; }

        // Active-key metadata (the raw key itself is never recoverable).
        public string? ActiveKeyPrefix { get; set; }
        public DateTime? ActiveKeyCreatedAt { get; set; }
        public DateTime? ActiveKeyLastUsedAt { get; set; }
    }

    /// <summary>Payload of the B2B access application form.</summary>
    public class B2BRequestFormViewModel
    {
        [Required(ErrorMessage = "Business registration number is required.")]
        [MaxLength(100)]
        [Display(Name = "Business Registration Number")]
        public string BusinessRegistrationNumber { get; set; } = string.Empty;

        [Required(ErrorMessage = "License number is required.")]
        [MaxLength(100)]
        [Display(Name = "Drug License Number")]
        public string LicenseNumber { get; set; } = string.Empty;

        [Url(ErrorMessage = "Webhook URL must be a valid absolute http(s) URL.")]
        [MaxLength(500)]
        [Display(Name = "ERP/POS Webhook URL (optional)")]
        public string? WebhookUrl { get; set; }
    }

    /// <summary>Admin approval queue listing every PENDING B2B application.</summary>
    public class B2BRequestsViewModel
    {
        public List<B2BRequestRowViewModel> Rows { get; set; } = new();
    }

    public class B2BRequestRowViewModel
    {
        public Guid PharmacyId { get; set; }
        public string PharmacyName { get; set; } = string.Empty;
        public string City { get; set; } = string.Empty;
        public string OwnerName { get; set; } = string.Empty;
        public string OwnerEmail { get; set; } = string.Empty;
        public string BusinessRegistrationNumber { get; set; } = string.Empty;
        public string LicenseNumber { get; set; } = string.Empty;
        public string? WebhookUrl { get; set; }
        public DateTime? SubmittedAt { get; set; }
        public string SubmittedText => SubmittedAt?.ToString("dd MMM yyyy, HH:mm 'UTC'") ?? "—";
    }

    /// <summary>Printable B2B tax invoice (GET /B2B/Invoice/{orderId}).</summary>
    public class B2BInvoiceViewModel
    {
        public Guid OrderId { get; set; }
        public string OrderNumber { get; set; } = string.Empty;
        public DateTime IssuedAt { get; set; }
        public string? Notes { get; set; }

        public string BuyerPharmacyName { get; set; } = string.Empty;
        public string BuyerAddress { get; set; } = string.Empty;
        public string BuyerLicenseNumber { get; set; } = string.Empty;

        public string SellerPharmacyName { get; set; } = string.Empty;
        public string SellerAddress { get; set; } = string.Empty;
        public string SellerLicenseNumber { get; set; } = string.Empty;

        public List<B2BInvoiceLineViewModel> Lines { get; set; } = new();

        public decimal Subtotal { get; set; }
        public decimal Tax { get; set; }
        public decimal TotalPaid { get; set; }
        public string PaymentStatus { get; set; } = string.Empty;

        public IEnumerable<IGrouping<string, B2BInvoiceLineViewModel>> LinesByMedicine =>
            Lines.GroupBy(l => l.MedicineName);
    }

    public class B2BInvoiceLineViewModel
    {
        public string MedicineName { get; set; } = string.Empty;
        public string BatchNumber { get; set; } = string.Empty;
        public DateTime ExpiryDate { get; set; }
        public int Quantity { get; set; }
        public decimal UnitPrice { get; set; }
        public decimal LineTotal { get; set; }
    }

    /// <summary>Payload of the browser-side emergency transfer request (POST /B2B/RequestTransfer).</summary>
    public class B2BTransferFormViewModel
    {
        [Required(ErrorMessage = "Supplier pharmacy is required.")]
        public Guid SupplierPharmacyId { get; set; }

        [Required(ErrorMessage = "Medicine is required.")]
        public Guid MedicineId { get; set; }

        [Range(1, int.MaxValue, ErrorMessage = "Quantity must be at least 1.")]
        public int Quantity { get; set; }

        [MaxLength(500)]
        public string? Reason { get; set; }

        [MaxLength(500)]
        public string? DeliveryNotes { get; set; }
    }
}
