using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace BookEase.Models
{
    [Keyless]
    public class InventoryStatusView
    {
        public int BookId { get; set; }
        public string Title { get; set; } = "";
        public string Author { get; set; } = "";
        public string? ISBN { get; set; }
        public string? Category { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal Price { get; set; }

        public int StocksLeft { get; set; }
        public string? ImageUrl { get; set; }
        public int TotalSold { get; set; }
        public string Status { get; set; } = "In Stock";
    }
}
