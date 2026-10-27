using System;
using System.Collections.Generic;

namespace MediGuard.Models.ViewModels
{
    public class InventoryIndexViewModel
    {
        public string SearchTerm { get; set; } = string.Empty;

        /// <summary>all | low | expiring | expired — which slice of the list is shown.</summary>
        public string View { get; set; } = "all";

        public List<InventoryBatchRowViewModel> Rows { get; set; } = new();

        public int ActiveBatchCount { get; set; }

        public int TotalUnitsInStock { get; set; }

        public int LowStockCount { get; set; }

        public int ExpiringCount { get; set; }

        public int ExpiredCount { get; set; }

        public decimal StockValue { get; set; }
    }

    public class InventoryBatchRowViewModel
    {
        public Guid BatchId { get; set; }
        public Guid MedicineId { get; set; }
        public string BatchNumber { get; set; } = string.Empty;
        public string BrandName { get; set; } = string.Empty;
        public string GenericName { get; set; } = string.Empty;
        public string Unit { get; set; } = string.Empty;
        public int RemainingQuantity { get; set; }
        public int LowStockThreshold { get; set; }
        public decimal SellingPrice { get; set; }
        public DateTime ManufacturingDate { get; set; }
        public DateTime ExpiryDate { get; set; }
        public int DaysToExpiry { get; set; }
        public string ExpiryStatus { get; set; } = string.Empty;
        public bool IsLowStock { get; set; }
        public string Status { get; set; } = string.Empty;
    }

    public class RestockBatchViewModel
    {
        public string BatchNumber { get; set; } = string.Empty;
        public Guid? BatchId { get; set; }
        public int AddQuantity { get; set; }
        public decimal? SellingPrice { get; set; }
    }
}
