namespace BookEase.Models
{
    public class Invoice
    {
        public int Id { get; set; }
        public string InvoiceNumber { get; set; } = "";
        public int OrderId { get; set; }
        public string OrderNumber { get; set; } = "";
        public string CustomerEmail { get; set; } = "";
        public DateTime IssuedDate { get; set; } = DateTime.Now;
        public DateTime? DueDate { get; set; }
        public decimal Amount { get; set; }
        public string Status { get; set; } = "Unpaid"; // Unpaid, Paid, Overdue
    }
}
