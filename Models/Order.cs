using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace BookEase.Models
{
    [Table("Orders")]
    public class Order
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public int UserId { get; set; }

        [StringLength(50)]
        public string OrderNumber { get; set; } = "";

        public DateTime OrderDate { get; set; } = DateTime.UtcNow;

        [Column(TypeName = "decimal(18,2)")]
        public decimal TotalAmount { get; set; }

        [Required]
        [StringLength(30)]
        public string PaymentStatus { get; set; } = "Pending"; // Pending, Paid, Failed, Refunded, Voided

        [Required]
        [StringLength(30)]
        public string ShippingStatus { get; set; } = "Pending"; // Pending, Processing, Shipped, Delivered, Returned, Cancellation Requested, In Review, Cancelled

        public DateTime? ShippedDate { get; set; }
        public DateTime? DeliveredDate { get; set; }
        [StringLength(1000)]
        public string? CancellationReason { get; set; }

        [ForeignKey("UserId")]
        public User? User { get; set; }

        public List<OrderItem> Items { get; set; } = new();
        public List<Payment> Payments { get; set; } = new();
        public bool IsActive { get; set; } = true;
        public bool InventorySynced { get; set; } = false;
        public bool InventoryReversed { get; set; } = false;
    }

    [Table("OrderItems")]
    public class OrderItem
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public int OrderId { get; set; }

        public int? BookId { get; set; }

        [StringLength(500)]
        public string BookTitle { get; set; } = "";

        [StringLength(1000)]
        public string ImageUrl { get; set; } = "";

        public int Quantity { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal Subtotal { get; set; }

        [ForeignKey("OrderId")]
        public Order? Order { get; set; }

        [ForeignKey("BookId")]
        public Book? Book { get; set; }
    }
}
