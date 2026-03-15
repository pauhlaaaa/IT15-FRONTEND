using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace BookEase.Models
{
    [Table("DamagedInventory")]
    public class DamagedInventory
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public int OrderId { get; set; }

        public int? OrderItemId { get; set; }
        public int? BookId { get; set; }
        public int? TicketId { get; set; }

        [StringLength(500)]
        public string BookTitle { get; set; } = "";

        public int Quantity { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal UnitPrice { get; set; }

        [StringLength(200)]
        public string Reason { get; set; } = "Damaged Goods";

        public DateTime LoggedAt { get; set; } = DateTime.UtcNow;
        public bool IsActive { get; set; } = true;

        [ForeignKey("OrderId")]
        public Order? Order { get; set; }

        [ForeignKey("BookId")]
        public Book? Book { get; set; }

        [ForeignKey("TicketId")]
        public SupportTicket? Ticket { get; set; }
    }
}
