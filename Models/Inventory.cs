using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace BookEase.Models
{
    [Table("Inventory")]
    public class Inventory
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public int BookId { get; set; }

        [Range(0, int.MaxValue)]
        public int Quantity { get; set; } = 0;

        [ForeignKey("BookId")]
        public Book? Book { get; set; }
    }
}
