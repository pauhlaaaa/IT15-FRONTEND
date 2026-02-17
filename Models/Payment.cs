using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace BookEase.Models
{
    [Table("Payments")]
    public class Payment
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public int OrderId { get; set; }

        public DateTime PaymentDate { get; set; } = DateTime.UtcNow;

        [Column(TypeName = "decimal(18,2)")]
        public decimal Amount { get; set; }

        [Required]
        [StringLength(30)]
        public string PaymentStatus { get; set; } = "Pending"; // Pending, Paid, Failed, Refunded

        [StringLength(50)]
        public string? PaymentMethod { get; set; } // card, gcash, paymaya

        [StringLength(200)]
        public string? TransactionId { get; set; } // PayMongo checkout session ID

        [ForeignKey("OrderId")]
        public Order? Order { get; set; }
    }
}
