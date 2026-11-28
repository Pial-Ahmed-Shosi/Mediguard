using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Linq;

namespace MediGuard.Models.ViewModels
{
    /// <summary>
    /// Presentation data only. Contains NO payment-provider lifecycle state - the provider
    /// handshake stays server-side in <see cref="Services.OrderPlacementService"/>.
    /// </summary>
    public class PaymentCheckoutViewModel
    {
        public Guid OrderId { get; set; }

        public string OrderNumber { get; set; } = string.Empty;

        /// <summary>Set when a previous checkout attempt was rejected; shown above the form.</summary>
        public string? ErrorMessage { get; set; }

        /// <summary>True when the order is held for pharmacist verification.</summary>
        public bool RequiresPrescription { get; set; }

        // ---- Customer (sidebar + delivery prefill) ----
        public string CustomerName { get; set; } = string.Empty;
        public string CustomerEmail { get; set; } = string.Empty;
        public string CustomerPhone { get; set; } = string.Empty;

        [Display(Name = "Full address")]
        public string ShippingAddress { get; set; } = string.Empty;

        public string CustomerInitials =>
            string.Concat(
                (CustomerName ?? string.Empty)
                    .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .Take(2)
                    .Select(p => char.ToUpperInvariant(p[0])));

        // ---- Pharmacy ----
        public string PharmacyName { get; set; } = string.Empty;
        public string PharmacyAddress { get; set; } = string.Empty;
        public bool PharmacyVerified { get; set; }

        // ---- Items ----
        public List<PaymentCheckoutItemViewModel> Items { get; set; } = new();

        /// <summary>Instruments the customer stored earlier; offered as one-tap payment choices.</summary>
        public List<SavedPaymentMethodOptionModel> SavedMethods { get; set; } = new();

        public List<SavedPaymentMethodOptionModel> SavedWallets =>
            SavedMethods.Where(s => s.Kind == MediGuard.Models.SavedPaymentMethod.KindWallet).ToList();

        public List<SavedPaymentMethodOptionModel> SavedCards =>
            SavedMethods.Where(s => s.Kind == MediGuard.Models.SavedPaymentMethod.KindCard).ToList();

        // ---- Amounts (display only; the server re-prices when the order was created) ----
        public decimal Subtotal { get; set; }
        public decimal DeliveryFee { get; set; }
        public decimal TotalAmount { get; set; }

        public string EstimatedDelivery { get; set; } = "within 1-2 hours";
    }

    public class PaymentCheckoutItemViewModel
    {
        public string MedicineName { get; set; } = string.Empty;
        public string DosageForm { get; set; } = string.Empty;   // e.g. "Capsule"
        public string Strength { get; set; } = string.Empty;     // e.g. "300 mg"
        public string Manufacturer { get; set; } = string.Empty;
        public string PackagingNote { get; set; } = string.Empty;
        public string ImageUrl { get; set; } = string.Empty;

        public int Quantity { get; set; } = 1;
        public decimal UnitPrice { get; set; }
        public decimal LineTotal { get; set; }

        public bool RequiresPrescription { get; set; }

        public string BadgeText
        {
            get
            {
                var parts = new List<string>();

                if (!string.IsNullOrWhiteSpace(DosageForm))
                {
                    parts.Add(DosageForm);
                }

                if (!string.IsNullOrWhiteSpace(Strength))
                {
                    parts.Add(Strength);
                }

                if (RequiresPrescription)
                {
                    parts.Add("Rx required");
                }

                return string.Join(" | ", parts);
            }
        }
    }

    public class SavedPaymentMethodOptionModel
    {
        public Guid Id { get; set; }
        public string Kind { get; set; } = "WALLET";
        public string Provider { get; set; } = "BKASH";
        public string? Label { get; set; }
        public string AccountTail { get; set; } = string.Empty;
        public bool IsDefault { get; set; }

        public string ProviderTitle => Provider switch
        {
            "BKASH" => "bKash",
            "NAGAD" => "Nagad",
            "ROCKET" => "Rocket",
            _ => "Card",
        };

        public string DisplayName =>
            string.IsNullOrWhiteSpace(Label) ? $"{ProviderTitle} {AccountTail}" : $"{ProviderTitle} · {Label}";
    }
}
