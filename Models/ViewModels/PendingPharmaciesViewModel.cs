using System;
using System.Collections.Generic;

namespace MediGuard.Models.ViewModels
{
    /// <summary>Admin queue of self-registered pharmacy managers awaiting verification.</summary>
    public class PendingPharmaciesViewModel
    {
        public List<PendingPharmacyRow> Rows { get; set; } = new();
    }

    public class PendingPharmacyRow
    {
        public string ManagerId { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string? PhoneNumber { get; set; }
        public DateTime SubmittedAt { get; set; }

        public Guid PharmacyId { get; set; }
        public string PharmacyName { get; set; } = string.Empty;
        public string PharmacyDomain { get; set; } = string.Empty;
        public string LicenseNumber { get; set; } = string.Empty;
        public string City { get; set; } = string.Empty;
        public string Address { get; set; } = string.Empty;
        public bool PharmacyIsActive { get; set; }

        public string SubmittedText => SubmittedAt.ToLocalTime().ToString("dd MMM yyyy, hh:mm tt");
    }
}
