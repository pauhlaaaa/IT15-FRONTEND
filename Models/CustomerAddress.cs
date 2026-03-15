using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace BookEase.Models
{
    [Table("CustomerAddresses")]
    public class CustomerAddress
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public int UserId { get; set; }

        [StringLength(60)]
        public string Label { get; set; } = "Address";

        [StringLength(120)]
        public string RecipientName { get; set; } = string.Empty;

        [StringLength(220)]
        public string AddressLine1 { get; set; } = string.Empty;

        [StringLength(220)]
        public string AddressLine2 { get; set; } = string.Empty;

        [StringLength(120)]
        public string City { get; set; } = string.Empty;

        [StringLength(20)]
        public string PostalCode { get; set; } = string.Empty;

        [StringLength(20)]
        public string PhoneNumber { get; set; } = string.Empty;

        public bool IsDefault { get; set; } = false;
        public bool IsActive { get; set; } = true;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

        [ForeignKey("UserId")]
        public User? User { get; set; }
    }
}
