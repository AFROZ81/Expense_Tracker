using ExpenseTracker.Models.Entities;

namespace ExpenseTracker.Models.ViewModels
{
    public class DashboardViewModel
    {
        public decimal TotalExpense { get; set; }
        public decimal ThisMonthExpense { get; set; }
        public decimal LastMonthExpense { get; set; }

        public decimal TotalIncome { get; set; }
        public decimal ThisMonthIncome { get; set; }
        public decimal NetBalance => Accounts?.Sum(a => a.CurrentBalance) ?? 0m;

        public List<MonthlySummaryViewModel> CategorySummary { get; set; } = new();
        public List<BudgetStatusViewModel> BudgetSummary { get; set; } = new();
        public List<Account> Accounts { get; set; } = new();
        public List<DailyExpenseViewModel> DailyExpenses { get; set; } = new();
    }

    public class DailyExpenseViewModel
    {
        public DateTime Date { get; set; }
        public decimal Total { get; set; }
    }
}
