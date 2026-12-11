using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ExpenseTracker.Models.Entities;

public enum ObligationKind { Debt, Lent }

public class TrackedObligation
{
    public int Id { get; set; }
    public ObligationKind Kind { get; set; }
    [Required, StringLength(120)] public string Counterparty { get; set; } = string.Empty;
    [Column(TypeName = "decimal(18,2)")] public decimal Principal { get; set; }
    public int? OpeningAccountId { get; set; }
    public Account? OpeningAccount { get; set; }
    public DateTime? DueDate { get; set; }
    [StringLength(500)] public string? Notes { get; set; }
    public string? UserId { get; set; }
    public DateTime CreatedOn { get; set; } = DateTime.Now;
    public ICollection<ObligationPayment> Payments { get; set; } = new List<ObligationPayment>();
}

public class ObligationPayment
{
    public int Id { get; set; }
    public int TrackedObligationId { get; set; }
    public TrackedObligation TrackedObligation { get; set; } = null!;
    [Column(TypeName = "decimal(18,2)")] public decimal Amount { get; set; }
    public DateTime PaymentDate { get; set; }
    public int AccountId { get; set; }
    public Account Account { get; set; } = null!;
    [StringLength(250)] public string? Note { get; set; }
    public string? UserId { get; set; }
    public DateTime CreatedOn { get; set; } = DateTime.Now;
}
