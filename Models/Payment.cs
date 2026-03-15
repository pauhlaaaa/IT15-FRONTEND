using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace BookEase.Models
{
    [Table("Payments")]
    public class Payment
    {
        public int Id { get; set; }

        public int OrderId { get; set; }

        public DateTime PaymentDate { get; set; } = DateTime.UtcNow;

        [Column(TypeName = "decimal(18,2)")]
        public decimal Amount { get; set; }

        [StringLength(50)]
        public string PaymentStatus { get; set; } = "Pending";

        [StringLength(100)]
        public string? PaymentMethod { get; set; }

        [ForeignKey("OrderId")]
        public Order? Order { get; set; }
        public bool IsActive { get; set; } = true;
    }
}
