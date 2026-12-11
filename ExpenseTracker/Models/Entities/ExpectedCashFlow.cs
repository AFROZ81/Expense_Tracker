using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ExpenseTracker.Models.Entities;

public class ExpectedCashFlow
{
    public int Id { get; set; }

    [Required]
    public TransactionType Type { get; set; }

    [Required, StringLength(120)]
    public string Description { get; set; } = string.Empty;

    [Column(TypeName = "decimal(18,2)")]
    public decimal Amount { get; set; }

    public DateTime ExpectedDate { get; set; }

    public int? AccountId { get; set; }
    public Account? Account { get; set; }

    public string? UserId { get; set; }
    public DateTime CreatedOn { get; set; } = DateTime.Now;
}
