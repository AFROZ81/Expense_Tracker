using ExpenseTracker.Data;
using ExpenseTracker.Models.Entities;

namespace ExpenseTracker.Services
{
    public sealed class BudgetCalculationService : IBudgetCalculationService
    {
        private readonly ApplicationDbContext _context;

        public BudgetCalculationService(ApplicationDbContext context) => _context = context;

        public decimal GetActualSpending(Budget budget, string userId)
        {
            var endExclusive = budget.PeriodEnd.Date.AddDays(1);
            return _context.Expenses.Where(expense => expense.UserId == userId
                    && expense.CategoryId == budget.CategoryId
                    && expense.Category.Name != "To Cash"
                    && expense.ExpenseDate >= budget.PeriodStart.Date
                    && expense.ExpenseDate < endExclusive)
                .Sum(expense => (decimal?)expense.Amount) ?? 0m;
        }

        public decimal GetCarryover(Budget budget, string userId)
        {
            var previousBudgets = _context.Budgets
                .Where(previous => previous.UserId == userId && previous.CategoryId == budget.CategoryId
                    && previous.PeriodEnd < budget.PeriodStart)
                .OrderBy(previous => previous.PeriodStart)
                .ToList();

            decimal carryover = 0m;
            DateTime? previousEnd = null;
            foreach (var previous in previousBudgets)
            {
                if (previousEnd.HasValue && previous.PeriodStart.Date != previousEnd.Value.Date.AddDays(1))
                    carryover = 0m;
                var available = previous.Amount + carryover;
                var spent = GetActualSpending(previous, userId);
                carryover = previous.RolloverEnabled ? Math.Max(0m, available - spent) : 0m;
                previousEnd = previous.PeriodEnd.Date;
            }

            return previousEnd.HasValue && previousEnd.Value.Date.AddDays(1) == budget.PeriodStart.Date
                ? carryover
                : 0m;
        }
    }
}
