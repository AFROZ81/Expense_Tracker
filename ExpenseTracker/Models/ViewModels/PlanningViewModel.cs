using ExpenseTracker.Models.Entities;

namespace ExpenseTracker.Models.ViewModels;

public class PlanningViewModel
{
    public List<GoalRow> Goals { get; set; } = new();
    public List<ObligationRow> Obligations { get; set; } = new();
    public List<Subscription> Subscriptions { get; set; } = new();
    public List<Account> Accounts { get; set; } = new();
}

public class GoalRow
{
    public SavingsGoal Goal { get; set; } = null!;
    public decimal Saved { get; set; }
    public List<SavingsGoalContribution> Contributions { get; set; } = new();
}

public class ObligationRow
{
    public TrackedObligation Obligation { get; set; } = null!;
    public decimal Repaid { get; set; }
    public decimal Outstanding => Math.Max(0, Obligation.Principal - Repaid);
    public List<ObligationPayment> Payments { get; set; } = new();
}
