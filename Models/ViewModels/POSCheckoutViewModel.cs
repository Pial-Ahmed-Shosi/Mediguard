using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace MediGuard.Models.ViewModels
{
    /// <summary>
    /// Payload sent by the POS counter when a walk-in sale is completed.
    /// Prices and stock are always re-verified server-side; the client only
    /// supplies which medicine and how many units the cashier is selling.
    /// </summary>
    public class POSCheckoutViewModel
    {
        [Required]
        [AllowedValues("CASH", "CARD")]
        public string PaymentMethod { get; set; } = "CASH";

        [Required]
        [MinLength(1)]
        public List<POSCartLineViewModel> Items { get; set; } = new();
    }

    /// <summary>One cart line on the POS counter (medicine + quantity).</summary>
    public class POSCartLineViewModel
    {
        [Required]
        public Guid MedicineId { get; set; }

        [Range(1, int.MaxValue)]
        public int Quantity { get; set; } = 1;
    }

    /// <summary>JSON row returned by /POS/SearchMedicines for the product grid.</summary>
    public class POSProductViewModel
    {
        public Guid MedicineId { get; set; }
        public string BrandName { get; set; } = string.Empty;
        public string GenericName { get; set; } = string.Empty;
        public string Unit { get; set; } = string.Empty;
        public string? Barcode { get; set; }
        public decimal UnitPrice { get; set; }
        public int AvailableStock { get; set; }
        public bool RequiresPrescription { get; set; }
    }
}
