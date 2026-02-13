namespace BookEase.Models
{
    public class SupportTicket
    {
        public int Id { get; set; }
        public string TicketNumber { get; set; } = "";
        public string CustomerEmail { get; set; } = "";
        public string Subject { get; set; } = "";
        public string Message { get; set; } = "";
        public string? RelatedOrderNumber { get; set; }
        public string Status { get; set; } = "Open"; // Open, In Progress, Resolved, Closed
        public string Priority { get; set; } = "Normal"; // Low, Normal, High, Urgent
        public DateTime CreatedDate { get; set; } = DateTime.Now;
        public DateTime? ResolvedDate { get; set; }
        public List<TicketReply> Replies { get; set; } = new();
    }

    public class TicketReply
    {
        public int Id { get; set; }
        public int TicketId { get; set; }
        public string Author { get; set; } = "";
        public string AuthorRole { get; set; } = "Customer"; // Customer, Staff, Admin
        public string Message { get; set; } = "";
        public DateTime CreatedDate { get; set; } = DateTime.Now;
    }
}
