using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace BookEase.Models
{
    [Table("RoleModuleAccesses")]
    public class RoleModuleAccess
    {
        [Key]
        public int Id { get; set; }

        [Required, StringLength(20)]
        public string Role { get; set; } = "";

        [Required, StringLength(100)]
        public string ModuleKey { get; set; } = "";

        public bool IsEnabled { get; set; } = true;

        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }
}
