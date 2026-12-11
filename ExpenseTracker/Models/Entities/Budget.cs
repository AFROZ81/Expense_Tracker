using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ExpenseTracker.Models.Entities
{
    public enum BudgetPeriodType
    {
        Monthly,
        Quarterly,
        Yearly,
        Custom
    }

    public class Budget
    {
        public int Id { get; set; }

        [Required]
        [Display(Name = "Category")]
        public int CategoryId { get; set; }

        [ForeignKey("CategoryId")]
        public Category Category { get; set; } = null!;

        [Required]
        [Column(TypeName = "decimal(10,2)")]
        [Range(0.01, double.MaxValue, ErrorMessage = "Budget amount must be greater than 0")]
        public decimal Amount { get; set; }

        [Required]
        public int Month { get; set; }

        [Required]
        public int Year { get; set; }

        [Required]
        public BudgetPeriodType PeriodType { get; set; } = BudgetPeriodType.Monthly;

        [Required]
        [Column(TypeName = "date")]
        public DateTime PeriodStart { get; set; }

        [Required]
        [Column(TypeName = "date")]
        public DateTime PeriodEnd { get; set; }

        public bool RolloverEnabled { get; set; }

        [Range(1, 100)]
        public int AlertThresholdPercent { get; set; } = 80;

        public string? UserId { get; set; }
        public virtual ApplicationUser? User { get; set; }

        public DateTime CreatedOn { get; set; } = DateTime.Now;
    }
}
