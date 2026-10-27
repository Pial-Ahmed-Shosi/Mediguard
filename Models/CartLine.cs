using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MediGuard.Models
{
    /// <summary>
    /// One line in a signed-in customer's shopping cart. Quantities are re-validated
    /// against live stock when the cart is rendered and again at checkout.
    /// </summary>
    [Table("cart_items")]
    public class CartLine
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Required]
        [StringLength(450)]
        public string UserId { get; set; } = string.Empty;

        [Required]
        public Guid StorefrontProductId { get; set; }

        [Range(1, 999)]
        public int Quantity { get; set; } = 1;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public DateTime? UpdatedAt { get; set; }

        [ForeignKey("UserId")]
        public virtual ApplicationUser? User { get; set; }

        [ForeignKey("StorefrontProductId")]
        public virtual StorefrontProduct? Product { get; set; }
    }
}
