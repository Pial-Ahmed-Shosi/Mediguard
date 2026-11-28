using System;
using System.Collections.Generic;

namespace MediGuard.Models.ViewModels
{
    /// <summary>Unresolved stock and expiry alerts raised for one branch by the nightly sweep.</summary>
    public class BranchAlertFeedViewModel
    {
        public string PharmacyName { get; set; } = string.Empty;

        public List<BranchAlertItemViewModel> Items { get; set; } = new();

        public int CriticalCount => Items.Count(i => i.IsCritical);

        public int WarningCount => Items.Count(i => !i.IsCritical);

        public DateTime? LastSweepUtc { get; set; }

        public string LastSweepText => LastSweepUtc.HasValue
            ? OrderPresentation.Stamp(LastSweepUtc.Value)
            : "No sweep recorded yet";
    }

    public class BranchAlertItemViewModel
    {
        public int Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public string UrgencyLevel { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty;
        public Guid? BatchId { get; set; }
        public string? BatchNumber { get; set; }
        public DateTime CreatedAtUtc { get; set; }
        public DateTime? UpdatedAtUtc { get; set; }

        public bool IsCritical => string.Equals(UrgencyLevel, "CRITICAL", StringComparison.OrdinalIgnoreCase);

        public string Tone => IsCritical ? "danger" : "warning";

        public string Icon => string.Equals(Type, "LOW_STOCK", StringComparison.OrdinalIgnoreCase)
            ? "bi-boxes"
            : "bi-calendar-x";

        public string WhenText => OrderPresentation.TimeAgo(UpdatedAtUtc ?? CreatedAtUtc);

        /// <summary>Inventory slice that shows the batch behind this alert.</summary>
        public string? LinkUrl
        {
            get
            {
                if (BatchId == null)
                {
                    return null;
                }

                var slice = Type switch
                {
                    "LOW_STOCK" => "low",
                    "EXPIRY_ALERT" when IsCritical => "expired",
                    _ => "expiring"
                };

                return $"/Inventory?search={Uri.EscapeDataString(BatchNumber ?? string.Empty)}&view={slice}";
            }
        }
    }
}
