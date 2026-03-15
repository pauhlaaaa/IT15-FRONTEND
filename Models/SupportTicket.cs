using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace BookEase.Models
{
    [Table("SupportRequests")]
    public class SupportTicket
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public int UserId { get; set; }

        public int? OrderId { get; set; }

        [StringLength(50)]
        public string TicketNumber { get; set; } = "";

        [Required]
        [StringLength(200)]
        public string Subject { get; set; } = "";

        [Required]
        [StringLength(2000)]
        public string Description { get; set; } = "";

        [StringLength(2000)]
        public string Message { get; set; } = "";

        [StringLength(2000)]
        public string? StaffReply { get; set; }

        [Required]
        [StringLength(30)]
        public string Status { get; set; } = "Pending"; // Pending, In Review, Return Authorized, Replied, Closed

        [StringLength(20)]
        public string Priority { get; set; } = "Normal"; // Low, Normal, High, Urgent

        public DateTime CreatedDate { get; set; } = DateTime.UtcNow;

        public DateTime? ResolvedDate { get; set; }

        [ForeignKey("UserId")]
        public User? User { get; set; }

        [ForeignKey("OrderId")]
        public Order? Order { get; set; }

        [StringLength(500)]
        public string? AttachmentPath { get; set; }

        public List<TicketReply> Replies { get; set; } = new();
        public bool IsActive { get; set; } = true;
        public bool IsViewed { get; set; } = false;
    }

    [Table("TicketReplies")]
    public class TicketReply
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public int TicketId { get; set; }

        [StringLength(100)]
        public string Author { get; set; } = "";

        [StringLength(20)]
        public string AuthorRole { get; set; } = "Customer"; // Customer, Staff, Admin

        [Required]
        [StringLength(2000)]
        public string Message { get; set; } = "";

        public DateTime CreatedDate { get; set; } = DateTime.UtcNow;

        [ForeignKey("TicketId")]
        public SupportTicket? Ticket { get; set; }
    }
}
