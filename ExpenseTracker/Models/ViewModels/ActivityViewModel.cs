using ExpenseTracker.Models.Entities;

namespace ExpenseTracker.Models.ViewModels
{
    public class ActivityViewModel
    {
        public List<ActivityRowViewModel> Items { get; set; } = new();
        public List<Account> Accounts { get; set; } = new();
        public List<Category> ExpenseCategories { get; set; } = new();
        public List<IncomeCategory> IncomeCategories { get; set; } = new();
        public string? Type { get; set; }
        public int? AccountId { get; set; }
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
        public decimal? MinimumAmount { get; set; }
        public decimal? MaximumAmount { get; set; }
        public string? Search { get; set; }
        public int Page { get; set; }
        public int PageSize { get; set; }
        public int TotalCount { get; set; }
        public int TotalPages => Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize));
        public decimal ExpenseTotal { get; set; }
        public decimal IncomeTotal { get; set; }
    }

    public class ActivityRowViewModel
    {
        public int Id { get; set; }
        public string Type { get; set; } = string.Empty;
        public DateTime Date { get; set; }
        public DateTime CreatedOn { get; set; }
        public string Category { get; set; } = string.Empty;
        public int? CategoryId { get; set; }
        public string? Description { get; set; }
        public string? AccountName { get; set; }
        public int? AccountId { get; set; }
        public decimal Amount { get; set; }
    }
}
