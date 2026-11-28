using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace MediGuard.Models
{
    public class Pharmacy
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        [Required, MaxLength(255)]
        public string Name { get; set; } = string.Empty;

        [Required, MaxLength(100)]
        public string LicenseNumber { get; set; } = string.Empty;

        [Required, MaxLength(100)]
        public string Domain { get; set; } = string.Empty;

        [Required]
        public string Address { get; set; } = string.Empty;

        [Required, MaxLength(100)]
        public string City { get; set; } = string.Empty;

        public bool IsMediPlusActive { get; set; } = false;
        public DateTime? MediPlusExpiresAt { get; set; }

        // ---------------------------------------------------------------
        // Medi+ B2B Module: onboarding & API-key governance
        // ---------------------------------------------------------------

        /// <summary>True once the manager submits a B2B access request (kept for audit even after approval).</summary>
        public bool IsB2BRequested { get; set; } = false;

        /// <summary>When the current/most recent B2B application was submitted (drives the admin queue ordering).</summary>
        public DateTime? B2BRequestedAt { get; set; }

        /// <summary>Flipped on by an Admin when the B2B application is approved.</summary>
        public bool IsB2BEnabled { get; set; } = false;

        /// <summary>Allowed values: 'NONE', 'PENDING', 'ACTIVE', 'REJECTED'</summary>
        [Required, MaxLength(30)]
        public string B2BStatus { get; set; } = "NONE";

        [MaxLength(100)]
        public string? BusinessRegistrationNumber { get; set; }

        /// <summary>Optional endpoint the partner ERP/POS receives B2B webhooks on.</summary>
        [MaxLength(500)]
        public string? WebhookUrl { get; set; }

        /// <summary>New pharmacies start unapproved; an Admin flips this on with the manager account.</summary>
        public bool IsActive { get; set; } = true;

        /// <summary>Closed branches keep their catalogue visible but stop taking new orders.</summary>
        public bool IsOpen { get; set; } = true;

        public DateTime? OpenStatusChangedAt { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        // Existing Navigation Property (Users)
        public virtual ICollection<ApplicationUser> Users { get; set; } = new List<ApplicationUser>();

        // Ticket 19 Navigation Properties (Inventory Classification)
        public virtual ICollection<Category> Categories { get; set; } = new List<Category>();
        public virtual ICollection<Manufacturer> Manufacturers { get; set; } = new List<Manufacturer>();
    }
}