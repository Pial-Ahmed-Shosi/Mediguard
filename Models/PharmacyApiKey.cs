using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MediGuard.Models
{
    /// <summary>
    /// A B2B API key issued to a partner pharmacy for ERP/POS integration.
    /// Only the SHA-256 hash of the raw key is stored; the raw key is shown once
    /// at generation time and can never be recovered from the database.
    /// </summary>
    [Table("pharmacy_api_keys")]
    public class PharmacyApiKey
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Required]
        [Column("pharmacy_id")]
        public Guid PharmacyId { get; set; }

        /// <summary>First characters of the raw key (e.g. "mg_b2b_live_a1b2") shown in the UI for identification.</summary>
        [Required]
        [Column("key_prefix")]
        [MaxLength(40)]
        public string KeyPrefix { get; set; } = string.Empty;

        /// <summary>Lowercase hex SHA-256 hash of the full raw API key.</summary>
        [Required]
        [Column("api_key_hash")]
        [MaxLength(64)]
        public string ApiKeyHash { get; set; } = string.Empty;

        [Column("is_active")]
        public bool IsActive { get; set; } = true;

        [Column("created_at")]
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        [Column("last_used_at")]
        public DateTime? LastUsedAt { get; set; }

        // Navigation Properties
        [ForeignKey(nameof(PharmacyId))]
        public virtual Pharmacy? Pharmacy { get; set; }
    }
}
