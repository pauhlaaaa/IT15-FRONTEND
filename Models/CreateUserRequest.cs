using System.ComponentModel.DataAnnotations;

namespace BookEase.Models
{
    public class CreateUserRequest
    {
        [Required(ErrorMessage = "Full name is required.")]
        [StringLength(100, MinimumLength = 2, ErrorMessage = "Full name must be between 2 and 100 characters.")]
        public string FullName { get; set; } = string.Empty;

        [Required(ErrorMessage = "Email is required.")]
        [EmailAddress(ErrorMessage = "A valid email address is required.")]
        [StringLength(150)]
        public string Email { get; set; } = string.Empty;

        [Required(ErrorMessage = "Role is required.")]
        [RegularExpression("^(Admin|Staff)$", ErrorMessage = "Role must be either 'Admin' or 'Staff'.")]
        public string Role { get; set; } = "Staff";
    }

    public class ToggleStatusRequest
    {
        public int UserId { get; set; }
        public string Status { get; set; } = "Active";
    }
}
