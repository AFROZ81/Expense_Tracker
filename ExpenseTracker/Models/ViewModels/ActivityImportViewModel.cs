namespace ExpenseTracker.Models.ViewModels
{
    public class ActivityImportViewModel
    {
        public string Type { get; set; } = "Expense";
        public string? Token { get; set; }
        public string? FileName { get; set; }
        public List<ActivityImportRowViewModel> Rows { get; set; } = new();
        public int AddedCount { get; set; }
        public int DuplicateCount { get; set; }
        public int InvalidCount { get; set; }
        public string? Message { get; set; }
    }

    public class ActivityImportRowViewModel
    {
        public int RowNumber { get; set; }
        public DateTime Date { get; set; }
        public string Category { get; set; } = string.Empty;
        public string? Description { get; set; }
        public string Account { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string Status { get; set; } = "Ready";
        public string? Issue { get; set; }
        public int? CategoryId { get; set; }
        public int? AccountId { get; set; }
    }
}
