using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ExpenseTracker.Models.Entities;

public class SavingsGoal
{
    public int Id { get; set; }
    [Required, StringLength(120)] public string Name { get; set; } = string.Empty;
    [Column(TypeName = "decimal(18,2)")] public decimal TargetAmount { get; set; }
    public DateTime? TargetDate { get; set; }
    [StringLength(500)] public string? Notes { get; set; }
    public bool IsCompleted { get; set; }
    public string? UserId { get; set; }
    public DateTime CreatedOn { get; set; } = DateTime.Now;
    public ICollection<SavingsGoalContribution> Contributions { get; set; } = new List<SavingsGoalContribution>();
}

public class SavingsGoalContribution
{
    public int Id { get; set; }
    public int SavingsGoalId { get; set; }
    public SavingsGoal SavingsGoal { get; set; } = null!;
    [Column(TypeName = "decimal(18,2)")] public decimal Amount { get; set; }
    public DateTime ContributionDate { get; set; }
    [StringLength(250)] public string? Note { get; set; }
    public string? UserId { get; set; }
    public DateTime CreatedOn { get; set; } = DateTime.Now;
}
