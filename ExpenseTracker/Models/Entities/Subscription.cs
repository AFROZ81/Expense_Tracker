using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ExpenseTracker.Models.Entities;

public enum BillingFrequency { Weekly, Monthly, Quarterly, Yearly }

public class Subscription
{
    public int Id { get; set; }
    [Required, StringLength(120)] public string Name { get; set; } = string.Empty;
    [Column(TypeName = "decimal(18,2)")] public decimal Amount { get; set; }
    public BillingFrequency Frequency { get; set; } = BillingFrequency.Monthly;
    public DateTime NextDueDate { get; set; }
    [Range(0, 60)] public int ReminderDays { get; set; } = 3;
    public int? AccountId { get; set; }
    public Account? Account { get; set; }
    public bool IsActive { get; set; } = true;
    [StringLength(500)] public string? Notes { get; set; }
    public string? UserId { get; set; }
    public DateTime CreatedOn { get; set; } = DateTime.Now;
}
