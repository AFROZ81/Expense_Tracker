using ExpenseTracker.Models.Entities;

namespace ExpenseTracker.Services
{
    public interface IBudgetCalculationService
    {
        decimal GetActualSpending(Budget budget, string userId);
        decimal GetCarryover(Budget budget, string userId);
    }
}
