using ExpenseTracker.Models.Entities;

namespace ExpenseTracker.Models.ViewModels
{
    public class AccountActivityViewModel
    {
        public Account Account { get; set; } = null!;
        public List<AccountActivityRowViewModel> Rows { get; set; } = new();
        public decimal CalculatedBalance { get; set; }
        public decimal BalanceDifference => Account.CurrentBalance - CalculatedBalance;
        public int Page { get; set; }
        public int PageSize { get; set; }
        public int TotalCount { get; set; }
        public int TotalPages => Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize));
        public List<AccountReconciliation> Reconciliations { get; set; } = new();
    }

    public class AccountActivityRowViewModel
    {
        public DateTime Date { get; set; }
        public DateTime CreatedOn { get; set; }
        public string Type { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public decimal Amount { get; set; }
    }
}
