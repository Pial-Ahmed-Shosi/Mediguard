namespace MediGuard.Models.ViewModels
{
    /// <summary>
    /// One dashboard metric. Values are pre-formatted here because currency and count
    /// metrics render differently, and the KPI set differs per role.
    /// </summary>
    public class DashboardKpi
    {
        public string Label { get; init; } = string.Empty;
        public string Value { get; init; } = string.Empty;
        public string Icon { get; init; } = "bi-graph-up";

        /// <summary>neutral | success | warning | danger</summary>
        public string Tone { get; init; } = "neutral";

        /// <summary>Where the metric drills into; null renders a non-clickable tile.</summary>
        public string? Url { get; init; }

        public static string Bdt(decimal amount) => "৳ " + amount.ToString("N2");
    }

    public class DashboardSummaryViewModel
    {
        public string FullName { get; set; } = string.Empty;
        public string RoleName { get; set; } = string.Empty;
        public string PharmacyName { get; set; } = string.Empty;
        public Guid? PharmacyId { get; set; }
        public string? ProfilePhotoUrl { get; set; }

        /// <summary>True when the metrics are scoped to one branch rather than a single customer.</summary>
        public bool IsBranchScoped { get; set; }

        public IReadOnlyList<DashboardKpi> Kpis { get; set; } = Array.Empty<DashboardKpi>();

        /// <summary>
        /// Rider workspace payload. Only populated for the Deliveryman role, which renders the
        /// dedicated dispatch board instead of the generic quick-action grid.
        /// </summary>
        public RiderDashboardViewModel? Rider { get; set; }
    }
}
