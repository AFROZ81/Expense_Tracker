using System.ComponentModel.DataAnnotations;

namespace ExpenseTracker.Models.Entities
{
    public class Category
    {
        public int Id { get; set; }

        [Required]
        [StringLength(100)]
        public string Name { get; set; } = null!;

        public bool IsActive { get; set; } = true;

        [StringLength(50)]
        public string? Icon { get; set; }

        [StringLength(7)]
        public string? Color { get; set; }

        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;

        public string? UserId { get; set; }
        public virtual ApplicationUser? User { get; set; }
    }
}