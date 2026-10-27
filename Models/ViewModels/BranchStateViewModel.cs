using System;

namespace MediGuard.Models.ViewModels
{
    /// <summary>Trading state of the branch the signed-in manager belongs to.</summary>
    public class BranchStateViewModel
    {
        public string PharmacyName { get; set; } = string.Empty;
        public string PharmacyAddress { get; set; } = string.Empty;
        public string City { get; set; } = string.Empty;
        public bool IsOpen { get; set; }
        public DateTime? ChangedAtUtc { get; set; }

        /// <summary>True when the signed-in account may flip the trading state.</summary>
        public bool CanToggle { get; set; }

        public string ChangedAtText => ChangedAtUtc.HasValue
            ? OrderPresentation.Stamp(ChangedAtUtc.Value)
            : "Not recorded";

        public string FullAddress => string.IsNullOrWhiteSpace(PharmacyAddress)
            ? City
            : $"{PharmacyAddress}, {City}";
    }
}
