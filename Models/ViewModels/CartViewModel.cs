using System;
using System.Collections.Generic;
using System.Linq;

namespace MediGuard.Models.ViewModels
{
    public class CartViewModel
    {
        public List<CartLineViewModel> Lines { get; set; } = new();

        public Guid? PharmacyId { get; set; }
        public string? PharmacyName { get; set; }
        public string? PharmacyAddress { get; set; }

        public decimal Subtotal { get; set; }
        public decimal DeliveryFee { get; set; }
        public decimal Total => Subtotal + DeliveryFee;

        public bool ContainsPrescriptionMedicines => Lines.Any(l => l.RequiresPrescription);
        public int ItemCount => Lines.Sum(l => l.Quantity);
        public bool IsEmpty => Lines.Count == 0;
        public bool HasUnavailableItems => Lines.Any(l => !l.IsAvailable);
    }

    public class CartLineViewModel
    {
        public Guid LineId { get; set; }
        public Guid ProductId { get; set; }
        public Guid? MedicineId { get; set; }
        public string MedicineName { get; set; } = string.Empty;
        public string GenericName { get; set; } = string.Empty;
        public string? CategoryName { get; set; }
        public string? ImageUrl { get; set; }
        public string? PharmacyName { get; set; }
        public decimal UnitPrice { get; set; }
        public int Quantity { get; set; }
        public int AvailableStock { get; set; }
        public decimal LineTotal { get; set; }
        public bool RequiresPrescription { get; set; }
        public bool IsAvailable => AvailableStock > 0 && Quantity <= AvailableStock;
    }

    /// <summary>Returned by every cart mutation so the browser can repaint the badge and totals.</summary>
    public class CartOperationResult
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
        public int ItemCount { get; set; }
        public decimal Subtotal { get; set; }
        public decimal DeliveryFee { get; set; }
        public decimal Total { get; set; }
    }
}
