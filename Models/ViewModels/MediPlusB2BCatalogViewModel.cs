using System;
using System.Collections.Generic;

namespace MediGuard.Models.ViewModels
{
    public class MediPlusB2BCatalogViewModel
    {
        public Guid PurchaserPharmacyId { get; set; }

        public string PurchaserPharmacyName { get; set; } = string.Empty;

        public List<PartnerBatchViewModel> Items { get; set; } = new();
    }

    public class PartnerBatchViewModel
    {
        public Guid MedicineId { get; set; }
        public Guid BatchId { get; set; }
        public string BrandName { get; set; } = string.Empty;
        public string GenericName { get; set; } = string.Empty;
        public string Unit { get; set; } = string.Empty;
        public string BatchNumber { get; set; } = string.Empty;
        public int AvailableQuantity { get; set; }
        public decimal UnitPrice { get; set; }
        public DateTime ExpiryDate { get; set; }
        public Guid SupplierPharmacyId { get; set; }
        public string SupplierPharmacyName { get; set; } = string.Empty;
        public string City { get; set; } = string.Empty;
    }
}
