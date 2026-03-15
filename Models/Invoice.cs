using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace BookEase.Models
{
    [Table("Invoices")]
    public class Invoice
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public int OrderId { get; set; }

        [StringLength(50)]
        public string InvoiceNumber { get; set; } = "";

        public DateTime InvoiceDate { get; set; } = DateTime.UtcNow;

        [Column(TypeName = "decimal(18,2)")]
        public decimal Amount { get; set; }

        [Required]
        [StringLength(30)]
        public string InvoiceStatus { get; set; } = "Issued"; // Issued, Refunded, Voided, Cancelled

        [ForeignKey("OrderId")]
        public Order? Order { get; set; }
        public bool IsActive { get; set; } = true;
    }
}
