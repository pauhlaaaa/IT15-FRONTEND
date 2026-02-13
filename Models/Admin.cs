using System.ComponentModel.DataAnnotations;

namespace BookEase.Models
{
    public class Admin
    {
        public int Id { get; set; }

        [Required]
        public string Name { get; set; }

        [Required]
        [EmailAddress]
        public string Email { get; set; }

        [Required]
        public string Role { get; set; }

        public string Status { get; set; } = "Active";
    }
}
