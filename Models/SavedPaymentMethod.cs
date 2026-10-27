using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MediGuard.Models
{
    /// <summary>
    /// A payment instrument a customer saved for reuse at checkout. Only masked display data is
    /// stored - never a full card number, wallet PIN or OTP.
    /// </summary>
    [Table("saved_payment_methods")]
    public class SavedPaymentMethod
    {
        public const string KindWallet = "WALLET";
        public const string KindCard = "CARD";

        [Key]
        [Column("id")]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Required]
        [MaxLength(450)]
        [Column("user_id")]
        public string UserId { get; set; } = string.Empty;

        /// <summary>WALLET or CARD.</summary>
        [Required]
        [MaxLength(20)]
        [Column("kind")]
        public string Kind { get; set; } = KindWallet;

        /// <summary>BKASH, NAGAD, ROCKET or CARD.</summary>
        [Required]
        [MaxLength(20)]
        [Column("provider")]
        public string Provider { get; set; } = "BKASH";

        [MaxLength(120)]
        [Column("label")]
        public string? Label { get; set; }

        /// <summary>Masked display value, e.g. 017**-**-341 or **** 4242.</summary>
        [Required]
        [MaxLength(64)]
        [Column("account_tail")]
        public string AccountTail { get; set; } = string.Empty;

        [Column("is_default")]
        public bool IsDefault { get; set; }

        [Column("created_at")]
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        [ForeignKey("UserId")]
        public virtual ApplicationUser? User { get; set; }

        public string DisplayName =>
            string.IsNullOrWhiteSpace(Label) ? ProviderTitleCase : $"{ProviderTitleCase} · {Label}";

        private string ProviderTitleCase => Provider switch
        {
            "BKASH" => "bKash",
            "NAGAD" => "Nagad",
            "ROCKET" => "Rocket",
            _ => "Card",
        };
    }
}
