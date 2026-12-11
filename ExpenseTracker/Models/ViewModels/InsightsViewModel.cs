using ExpenseTracker.Models.Entities;

namespace ExpenseTracker.Models.ViewModels;

public class InsightsViewModel
{
    public DateTime AsOfDate { get; set; }
    public decimal CurrentMonthExpense { get; set; }
    public decimal PreviousMonthExpense { get; set; }
    public decimal YearAgoExpense { get; set; }
    public decimal CurrentMonthIncome { get; set; }
    public decimal PreviousMonthIncome { get; set; }
    public decimal YearAgoIncome { get; set; }
    public decimal CurrentSavingsRate { get; set; }
    public decimal PreviousSavingsRate { get; set; }
    public decimal YearAgoSavingsRate { get; set; }
    public decimal CurrentBalance { get; set; }
    public decimal PreviousMonthBalance { get; set; }
    public decimal PreviousYearBalance { get; set; }
    public decimal CurrentRecurringSpend { get; set; }
    public decimal PreviousRecurringSpend { get; set; }
    public decimal ForecastMonthlySpend { get; set; }
    public decimal ForecastLow { get; set; }
    public decimal ForecastHigh { get; set; }
    public List<MonthlyInsightPoint> MonthlyTrend { get; set; } = new();
    public List<CategoryInsightRow> Categories { get; set; } = new();
    public List<BudgetPacingRow> Budgets { get; set; } = new();
    public List<UnusualExpenseRow> UnusualExpenses { get; set; } = new();
    public List<ForecastEventRow> Upcoming { get; set; } = new();
    public List<ExpectedCashFlow> ExpectedItems { get; set; } = new();
    public List<Account> Accounts { get; set; } = new();
}

public class MonthlyInsightPoint
{
    public string Label { get; set; } = string.Empty;
    public decimal Income { get; set; }
    public decimal Expense { get; set; }
}

public class CategoryInsightRow
{
    public string Name { get; set; } = string.Empty;
    public decimal Current { get; set; }
    public decimal Previous { get; set; }
    public decimal YearAgo { get; set; }
    public decimal ChangePercent => Previous > 0 ? (Current - Previous) / Previous * 100 : Current > 0 ? 100 : 0;
    public decimal YearChangePercent => YearAgo > 0 ? (Current - YearAgo) / YearAgo * 100 : Current > 0 ? 100 : 0;
}

public class BudgetPacingRow
{
    public string Category { get; set; } = string.Empty;
    public decimal Spent { get; set; }
    public decimal Limit { get; set; }
    public decimal ExpectedByToday { get; set; }
    public decimal UsedPercent => Limit > 0 ? Spent / Limit * 100 : 0;
    public bool AheadOfPace => Spent > ExpectedByToday && UsedPercent < 100;
}

public class UnusualExpenseRow
{
    public DateTime Date { get; set; }
    public string Category { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal Amount { get; set; }
    public decimal CategoryAverage { get; set; }
    public int Id { get; set; }
}

public class ForecastEventRow
{
    public DateTime Date { get; set; }
    public string Description { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public bool IsIncome { get; set; }
    public string Source { get; set; } = string.Empty;
}
