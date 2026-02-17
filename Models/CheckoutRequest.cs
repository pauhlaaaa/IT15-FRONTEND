using System.ComponentModel.DataAnnotations;

namespace BookEase.Models
{
    public class CheckoutRequest
    {
        [Required(ErrorMessage = "Amount is required.")]
        [Range(1, 1000000, ErrorMessage = "Amount must be between 1 and 1,000,000.")]
        public decimal Amount { get; set; }

        [Required(ErrorMessage = "Description is required.")]
        [StringLength(500, ErrorMessage = "Description cannot exceed 500 characters.")]
        public string Description { get; set; } = string.Empty;

        [Required(ErrorMessage = "Customer email is required.")]
        [EmailAddress(ErrorMessage = "A valid email address is required.")]
        public string CustomerEmail { get; set; } = string.Empty;
    }
}
