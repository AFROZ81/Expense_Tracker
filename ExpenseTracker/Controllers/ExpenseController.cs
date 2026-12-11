using ExpenseTracker.Data;
using ExpenseTracker.Models.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using ExpenseTracker.Models.ViewModels;
using Microsoft.AspNetCore.Authorization;
using System.Security.Claims;
using ExpenseTracker.Services;

namespace ExpenseTracker.Controllers
{
    [Authorize]
    public class ExpenseController : BaseController
    {
        private readonly ApplicationDbContext _context;
        private readonly IAccountBalanceService _balances;
        private readonly IBudgetCalculationService _budgetCalculations;

        public ExpenseController(ApplicationDbContext context, IAccountBalanceService balances, IBudgetCalculationService budgetCalculations)
        {
            _context = context;
            _balances = balances;
            _budgetCalculations = budgetCalculations;
        }

        private ExpenseSetupViewModel GetExpensePrerequisites(string? userId)
        {
            var hasAccounts = _context.Accounts.Any(a => a.IsActive && a.UserId == userId);
            var hasCategories = _context.Categories.Any(c => c.IsActive && c.UserId == userId && c.Name != "To Cash");
            return new ExpenseSetupViewModel
            {
                HasAccounts = hasAccounts,
                HasCategories = hasCategories
            };
        }

        // GET: Expense
        public IActionResult Index()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var prerequisites = GetExpensePrerequisites(userId);
            ViewBag.HasExpenseCategory = prerequisites.HasCategories;
            ViewBag.HasExpenseAccount = prerequisites.HasAccounts;
            var expenses = _context.Expenses
                .Include(e => e.Category)
                .Include(e => e.Account)
                .Where(e => e.UserId == userId)
                .OrderByDescending(e => e.ExpenseDate)
                .ThenByDescending(e => e.CreatedOn)
                .ToList();

            ViewBag.CategoryList = _context.Categories
                .Where(c => c.IsActive && c.UserId == userId)
                .Select(c => new SelectListItem(c.Name, c.Id.ToString()))
                .ToList();
            ViewBag.AccountList = _context.Accounts
                .Where(a => a.IsActive && a.UserId == userId)
                .Select(a => new SelectListItem(a.Name, a.Id.ToString()))
                .ToList();

            return View(expenses);
        }

        [HttpGet]
        public IActionResult CheckDuplicate(int categoryId, decimal amount, DateTime? date, int? accountId, string? description, int? excludeId)
        {
            if (!date.HasValue || categoryId <= 0 || amount <= 0 || !accountId.HasValue)
                return Json(new { duplicate = false });
            var day = date.Value.Date;
            var nextDay = day.AddDays(1);
            var normalizedDescription = description?.Trim() ?? string.Empty;
            var duplicate = _context.Expenses.Any(expense => expense.UserId == UserId
                && expense.CategoryId == categoryId && expense.AccountId == accountId
                && expense.Amount == amount && expense.ExpenseDate >= day && expense.ExpenseDate < nextDay
                && (expense.Description ?? string.Empty) == normalizedDescription
                && (!excludeId.HasValue || expense.Id != excludeId.Value));
            return Json(new { duplicate, message = "A matching expense with the same date, category, account, amount, and description already exists." });
        }

        // POST: Expense/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Create(Expense expense)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var prerequisites = GetExpensePrerequisites(userId);
            if (!prerequisites.HasAccounts || !prerequisites.HasCategories)
            {
                const string message = "Please add an active account and an expense category before recording expenses.";
                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                    return BadRequest(new { success = false, errors = new[] { message } });
                TempData["ErrorMessage"] = message;
                return RedirectToAction(nameof(Index));
            }

            var category = _context.Categories.FirstOrDefault(c => c.Id == expense.CategoryId && c.UserId == userId && c.IsActive);
            var account = expense.AccountId.HasValue
                ? _context.Accounts.FirstOrDefault(a => a.Id == expense.AccountId.Value && a.UserId == userId && a.IsActive)
                : null;
            if (expense.Amount <= 0) ModelState.AddModelError(nameof(expense.Amount), "Amount must be greater than zero.");
            if (expense.ExpenseDate == default) ModelState.AddModelError(nameof(expense.ExpenseDate), "Select an expense date.");
            else if (expense.ExpenseDate.Date > DateTime.Today) ModelState.AddModelError(nameof(expense.ExpenseDate), "Expense date cannot be in the future.");
            if (category == null) ModelState.AddModelError(nameof(expense.CategoryId), "Select an active expense category.");
            if (account == null) ModelState.AddModelError(nameof(expense.AccountId), "Select an active account that belongs to you.");

            if (ModelState.IsValid)
            {
                using var transaction = _context.Database.BeginTransaction();
                try
                {
                    expense.Id = 0;
                    expense.UserId = userId;
                    expense.CreatedOn = DateTime.Now;
                    _context.Expenses.Add(expense);

                    // Update Account Balance (deduct from selected account)
                    _balances.Adjust(userId!, account!.Id, -expense.Amount, requireActive: true);

                    // If expense is categorized as "To Cash", ensure a cash account exists and credit it
                    if (category!.Name == "To Cash")
                    {
                        var cashAccount = _context.Accounts.FirstOrDefault(a => a.Type == AccountType.Cash && a.UserId == userId);
                        if (cashAccount == null)
                        {
                            // Create a new cash account for the user
                            cashAccount = new Account
                            {
                                Name = "Cash",
                                Type = AccountType.Cash,
                                InitialBalance = 0,
                                CurrentBalance = 0,
                                UserId = userId,
                                IsActive = true
                            };
                            _context.Accounts.Add(cashAccount);
                            _context.SaveChanges();
                        }
                        _balances.Adjust(userId!, cashAccount.Id, expense.Amount, requireActive: true);
                    }

                    _context.SaveChanges();
                    transaction.Commit();
                    TempData["SuccessMessage"] = "Expense added successfully!";
                    return RedirectToAction(nameof(Index));
                }
                catch
                {
                    transaction.Rollback();
                    TempData["ErrorMessage"] = "Failed to add expense. Please try again.";
                    ModelState.AddModelError("", "Error saving expense. Please try again.");
                }
            }

            ViewBag.CategoryList = new SelectList(_context.Categories.Where(c => c.IsActive && c.UserId == userId), "Id", "Name", expense.CategoryId);
            ViewBag.AccountList = new SelectList(_context.Accounts.Where(a => a.IsActive && a.UserId == userId), "Id", "Name", expense.AccountId);
            return View(expense);
        }

        // POST: Expense/Edit
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Edit(Expense expense)
        {
            var existingExpense = _context.Expenses.Include(e => e.Category)
                .FirstOrDefault(e => e.Id == expense.Id && e.UserId == UserId);
            if (existingExpense == null) return NotFound();

            var newCategory = _context.Categories.FirstOrDefault(c => c.Id == expense.CategoryId && c.UserId == UserId && c.IsActive);
            var newAccount = expense.AccountId.HasValue
                ? _context.Accounts.FirstOrDefault(a => a.Id == expense.AccountId.Value && a.UserId == UserId && a.IsActive)
                : null;
            if (expense.Amount <= 0) ModelState.AddModelError(nameof(expense.Amount), "Amount must be greater than zero.");
            if (expense.ExpenseDate == default) ModelState.AddModelError(nameof(expense.ExpenseDate), "Select an expense date.");
            else if (expense.ExpenseDate.Date > DateTime.Today) ModelState.AddModelError(nameof(expense.ExpenseDate), "Expense date cannot be in the future.");
            if (newCategory == null) ModelState.AddModelError(nameof(expense.CategoryId), "Select an active expense category.");
            if (newAccount == null) ModelState.AddModelError(nameof(expense.AccountId), "Select an active account that belongs to you.");

            if (ModelState.IsValid)
            {
                using var transaction = _context.Database.BeginTransaction();
                try
                {
                    // Revert old balance
                    if (existingExpense.AccountId.HasValue)
                        _balances.Adjust(UserId!, existingExpense.AccountId, existingExpense.Amount);

                    // Revert old cash account if old category was "To Cash"
                    if (existingExpense.Category?.Name == "To Cash")
                    {
                        var oldCashAccount = _context.Accounts.FirstOrDefault(a => a.Type == AccountType.Cash && a.UserId == UserId);
                        if (oldCashAccount != null)
                        {
                            _balances.Adjust(UserId!, oldCashAccount.Id, -existingExpense.Amount);
                        }
                    }

                    // Apply new balance
                    _balances.Adjust(UserId!, newAccount!.Id, -expense.Amount, requireActive: true);

                    // Apply new cash account if new category is "To Cash"
                    if (newCategory!.Name == "To Cash")
                    {
                        var cashAccount = _context.Accounts.FirstOrDefault(a => a.Type == AccountType.Cash && a.UserId == UserId);
                        if (cashAccount == null)
                        {
                            cashAccount = new Account
                            {
                                Name = "Cash",
                                Type = AccountType.Cash,
                                InitialBalance = 0,
                                CurrentBalance = 0,
                                UserId = UserId,
                                IsActive = true
                            };
                            _context.Accounts.Add(cashAccount);
                            _context.SaveChanges();
                        }
                        _balances.Adjust(UserId!, cashAccount.Id, expense.Amount, requireActive: true);
                    }

                    existingExpense.CategoryId = expense.CategoryId;
                    existingExpense.Amount = expense.Amount;
                    existingExpense.ExpenseDate = expense.ExpenseDate;
                    existingExpense.Description = expense.Description;
                    existingExpense.AccountId = expense.AccountId;
                    _context.SaveChanges();
                    transaction.Commit();
                    TempData["SuccessMessage"] = "Expense updated successfully!";
                    return RedirectToAction(nameof(Index));
                }
                catch
                {
                    transaction.Rollback();
                    TempData["ErrorMessage"] = "Failed to update expense.";
                    ModelState.AddModelError("", "Error updating expense.");
                }
            }

            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            ViewBag.CategoryList = new SelectList(_context.Categories.Where(c => c.IsActive && c.UserId == userId), "Id", "Name", expense.CategoryId);
            ViewBag.AccountList = new SelectList(_context.Accounts.Where(a => a.IsActive && a.UserId == userId), "Id", "Name", expense.AccountId);
            return View(expense);
        }

        // GET: Expense/Delete/5
        public IActionResult Delete(int id)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var expense = _context.Expenses
                .Include(e => e.Category)
                .FirstOrDefault(e => e.Id == id && e.UserId == userId);
            if (expense == null) return NotFound();

            using var transaction = _context.Database.BeginTransaction();
            try
            {
                // Revert account balance
                if (expense.AccountId.HasValue)
                    _balances.Adjust(userId!, expense.AccountId, expense.Amount);

                // Revert cash account if category was "To Cash"
                if (expense.Category?.Name == "To Cash")
                {
                    var cashAccount = _context.Accounts.FirstOrDefault(a => a.Type == AccountType.Cash && a.UserId == userId);
                    if (cashAccount != null)
                    {
                        _balances.Adjust(userId!, cashAccount.Id, -expense.Amount);
                    }
                }

                _context.Expenses.Remove(expense);
                _context.SaveChanges();
                transaction.Commit();
                TempData["DeleteMessage"] = "Expense deleted successfully!";
            }
            catch
            {
                transaction.Rollback();
                TempData["ErrorMessage"] = "Failed to delete expense.";
            }

            return RedirectToAction(nameof(Index));
        }

        private List<MonthlySummaryViewModel> GetMonthlySummary(int selectedMonth, int selectedYear)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            return _context.Expenses
                .Include(e => e.Category)
                .Where(e =>
                    e.ExpenseDate.Month == selectedMonth &&
                    e.ExpenseDate.Year == selectedYear &&
                    e.UserId == userId &&
                    e.Category.Name != "To Cash")
                .GroupBy(e => e.Category.Name)
                .Select(g => new MonthlySummaryViewModel
                {
                    CategoryName = g.Key,
                    TotalAmount = g.Sum(x => x.Amount)
                })
                .ToList();
        }

        public IActionResult MonthlySummary(int? month, int? year)
        {
            int selectedMonth = month ?? DateTime.Now.Month;
            int selectedYear = year ?? DateTime.Now.Year;
            if (selectedMonth is < 1 or > 12 || selectedYear is < 1 or > 9999) return BadRequest();
            var summary = GetMonthlySummary(selectedMonth, selectedYear);
            ViewBag.Month = selectedMonth;
            ViewBag.Year = selectedYear;

            return View(summary);
        }

        [HttpGet]
        public IActionResult ExportMonthlySummary(int month, int year)
        {
            if (month is < 1 or > 12 || year is < 1 or > 9999) return BadRequest();
            var summary = GetMonthlySummary(month, year).OrderByDescending(x => x.TotalAmount).ToList();
            var total = summary.Sum(x => x.TotalAmount);
            using var workbook = new ClosedXML.Excel.XLWorkbook();
            var sheet = workbook.Worksheets.Add("Monthly Summary");
            sheet.ShowGridLines = false;
            sheet.Column("A").Width = 8;
            sheet.Column("B").Width = Math.Clamp(summary.Select(x => (x.CategoryName?.Length ?? 0) + 4).DefaultIfEmpty(20).Max(), 20, 30);
            sheet.Column("C").Width = 19;
            sheet.Column("D").Width = 12;
            sheet.Range("A1:D2").Merge().Value = "MONTHLY SPENDING REPORT";
            var title = sheet.Range("A1:D2");
            title.Style.Fill.BackgroundColor = ClosedXML.Excel.XLColor.FromHtml("#174E54");
            title.Style.Font.FontColor = ClosedXML.Excel.XLColor.White;
            title.Style.Font.Bold = true;
            title.Style.Font.FontSize = 18;
            title.Style.Alignment.Vertical = ClosedXML.Excel.XLAlignmentVerticalValues.Center;
            sheet.Range("A3:D3").Merge().Value = new DateTime(year, month, 1).ToString("MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture);
            sheet.Range("A3:D3").Style.Font.FontColor = ClosedXML.Excel.XLColor.FromHtml("#52676A");
            sheet.Range("A5:B5").Merge().Value = "TOTAL EXPENDITURE";
            sheet.Range("C5:D5").Merge().Value = "CATEGORIES";
            sheet.Range("A5:D5").Style.Font.Bold = true;
            sheet.Range("A5:D5").Style.Font.FontColor = ClosedXML.Excel.XLColor.FromHtml("#52676A");
            sheet.Range("A6:B6").Merge().Value = total;
            sheet.Cell("A6").Style.NumberFormat.Format = "₹ #,##0.00";
            sheet.Cell("A6").Style.Font.FontSize = 16;
            sheet.Cell("A6").Style.Font.Bold = true;
            sheet.Range("C6:D6").Merge().Value = summary.Count;
            sheet.Cell("C6").Style.Font.FontSize = 16;
            sheet.Cell("C6").Style.Font.Bold = true;
            sheet.Cell("A8").Value = "S. NO.";
            sheet.Cell("B8").Value = "CATEGORY";
            sheet.Cell("C8").Value = "AMOUNT";
            sheet.Cell("D8").Value = "SHARE";
            var header = sheet.Range("A8:D8");
            header.Style.Fill.BackgroundColor = ClosedXML.Excel.XLColor.FromHtml("#174E54");
            header.Style.Font.FontColor = ClosedXML.Excel.XLColor.White;
            header.Style.Font.Bold = true;
            sheet.Row(8).Height = 24;
            var row = 9;
            foreach (var item in summary)
            {
                sheet.Cell(row, 1).Value = row - 8;
                sheet.Cell(row, 2).Value = item.CategoryName;
                sheet.Cell(row, 3).Value = item.TotalAmount;
                sheet.Cell(row, 4).Value = total > 0 ? item.TotalAmount / total : 0;
                sheet.Cell(row, 3).Style.NumberFormat.Format = "₹ #,##0.00";
                sheet.Cell(row, 4).Style.NumberFormat.Format = "0.0%";
                if ((row - 9) % 2 == 0) sheet.Range(row, 1, row, 4).Style.Fill.BackgroundColor = ClosedXML.Excel.XLColor.FromHtml("#F1F7F6");
                sheet.Row(row).Height = 22;
                row++;
            }
            if (summary.Count == 0) { sheet.Range(row, 1, row, 4).Merge().Value = "No expenses for this period."; row++; }
            sheet.Cell(row, 2).Value = "TOTAL";
            sheet.Cell(row, 3).Value = total;
            sheet.Cell(row, 3).Style.NumberFormat.Format = "₹ #,##0.00";
            sheet.Range(row, 1, row, 4).Style.Font.Bold = true;
            sheet.Range(row, 1, row, 4).Style.Fill.BackgroundColor = ClosedXML.Excel.XLColor.FromHtml("#DFEDEA");
            var reportRange = sheet.Range(1, 1, row, 4);
            reportRange.Style.Alignment.Horizontal = ClosedXML.Excel.XLAlignmentHorizontalValues.Left;
            reportRange.Style.Alignment.Vertical = ClosedXML.Excel.XLAlignmentVerticalValues.Center;
            reportRange.Style.Alignment.Indent = 1;
            sheet.Range("A3:D3").Style.Alignment.Horizontal = ClosedXML.Excel.XLAlignmentHorizontalValues.Center;
            sheet.Range("A3:D3").Style.Alignment.Indent = 0;
            sheet.Range(9, 2, Math.Max(9, row - 1), 2).Style.Alignment.WrapText = true;
            for (var detailRow = 9; detailRow < row; detailRow++) sheet.Row(detailRow).AdjustToContents();

            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var expenses = _context.Expenses
                .Where(e => e.UserId == userId && e.ExpenseDate.Month == month &&
                            e.ExpenseDate.Year == year && e.Category.Name != "To Cash")
                .Select(e => new { Category = e.Category.Name, e.ExpenseDate, e.Description, e.Amount, Account = e.Account != null ? e.Account.Name : null })
                .ToList();
            var details = workbook.Worksheets.Add("Expense Details");
            details.ShowGridLines = false;
            details.Column("A").Width = 15;
            details.Column("B").Width = 32;
            details.Column("C").Width = 20;
            details.Column("D").Width = 19;
            details.Range("A1:D2").Merge().Value = "CATEGORY-WISE EXPENSES";
            var detailTitle = details.Range("A1:D2");
            detailTitle.Style.Fill.BackgroundColor = ClosedXML.Excel.XLColor.FromHtml("#174E54");
            detailTitle.Style.Font.FontColor = ClosedXML.Excel.XLColor.White;
            detailTitle.Style.Font.Bold = true;
            detailTitle.Style.Font.FontSize = 18;
            details.Range("A3:D3").Merge().Value = new DateTime(year, month, 1).ToString("MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture);
            var detailRowIndex = 5;
            foreach (var group in expenses.GroupBy(e => e.Category).OrderByDescending(g => g.Sum(e => e.Amount)))
            {
                details.Range(detailRowIndex, 1, detailRowIndex, 3).Merge().Value = group.Key;
                details.Cell(detailRowIndex, 4).Value = group.Sum(e => e.Amount);
                details.Cell(detailRowIndex, 4).Style.NumberFormat.Format = "₹ #,##0.00";
                var groupHeader = details.Range(detailRowIndex, 1, detailRowIndex, 4);
                groupHeader.Style.Fill.BackgroundColor = ClosedXML.Excel.XLColor.FromHtml("#DFEDEA");
                groupHeader.Style.Font.Bold = true;
                details.Row(detailRowIndex++).Height = 24;
                details.Cell(detailRowIndex, 1).Value = "DATE";
                details.Cell(detailRowIndex, 2).Value = "DESCRIPTION";
                details.Cell(detailRowIndex, 3).Value = "ACCOUNT";
                details.Cell(detailRowIndex, 4).Value = "AMOUNT";
                details.Range(detailRowIndex, 1, detailRowIndex, 4).Style.Font.Bold = true;
                details.Row(detailRowIndex++).Height = 22;
                foreach (var expense in group.OrderBy(e => e.ExpenseDate))
                {
                    details.Cell(detailRowIndex, 1).Value = expense.ExpenseDate;
                    details.Cell(detailRowIndex, 1).Style.DateFormat.Format = "dd mmm yyyy";
                    details.Cell(detailRowIndex, 2).Value = expense.Description ?? "—";
                    details.Cell(detailRowIndex, 3).Value = expense.Account ?? "—";
                    details.Cell(detailRowIndex, 4).Value = expense.Amount;
                    details.Cell(detailRowIndex, 4).Style.NumberFormat.Format = "₹ #,##0.00";
                    details.Range(detailRowIndex, 2, detailRowIndex, 3).Style.Alignment.WrapText = true;
                    details.Row(detailRowIndex++).AdjustToContents();
                }
                detailRowIndex++;
            }
            if (expenses.Count == 0) details.Range("A5:D5").Merge().Value = "No expenses for this period.";
            var detailRange = details.Range(1, 1, Math.Max(5, detailRowIndex - 1), 4);
            detailRange.Style.Alignment.Horizontal = ClosedXML.Excel.XLAlignmentHorizontalValues.Left;
            detailRange.Style.Alignment.Vertical = ClosedXML.Excel.XLAlignmentVerticalValues.Center;
            detailRange.Style.Alignment.Indent = 1;
            details.Range("A3:D3").Style.Alignment.Horizontal = ClosedXML.Excel.XLAlignmentHorizontalValues.Center;
            details.Range("A3:D3").Style.Alignment.Indent = 0;
            using var stream = new MemoryStream();
            workbook.SaveAs(stream);
            var monthName = new DateTime(year, month, 1).ToString("MMMM", System.Globalization.CultureInfo.InvariantCulture);
            return File(stream.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"{monthName}_Expenditure.xlsx");
        }

        public async Task<IActionResult> Dashboard()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (userId != null && !_context.Categories.Any(c => c.UserId == userId && c.Name.ToLower() == "to cash"))
            {
                _context.Categories.Add(new Category
                {
                    Name = "To Cash",
                    Icon = "arrow-left-right",
                    Color = "#8B5CF6",
                    IsActive = true,
                    UserId = userId
                });
                await _context.SaveChangesAsync();
            }
            var now = DateTime.Now;
            var trendStart = now.Date.AddMonths(-1);
            var trendEnd = now.Date.AddDays(1);
            var dailyExpenses = _context.Expenses
                .Where(e => e.UserId == userId && e.Category.Name != "To Cash" &&
                            e.ExpenseDate >= trendStart && e.ExpenseDate < trendEnd)
                .GroupBy(e => e.ExpenseDate.Date)
                .Select(g => new DailyExpenseViewModel { Date = g.Key, Total = g.Sum(e => e.Amount) })
                .ToList();

            // Expenses logic (exclude "To Cash" category as it's just an account-to-cash transfer)
            var thisMonthExpense = _context.Expenses
                .Include(e => e.Category)
                .Where(e => e.ExpenseDate.Month == now.Month &&
                            e.ExpenseDate.Year == now.Year &&
                            e.UserId == userId &&
                            e.Category.Name != "To Cash")
                .Sum(e => (decimal?)e.Amount) ?? 0;

            var lastMonthDate = now.AddMonths(-1);

            var lastMonthExpense = _context.Expenses
                .Include(e => e.Category)
                .Where(e => e.ExpenseDate.Month == lastMonthDate.Month &&
                            e.ExpenseDate.Year == lastMonthDate.Year &&
                            e.UserId == userId &&
                            e.Category.Name != "To Cash")
                .Sum(e => (decimal?)e.Amount) ?? 0;

            var totalExpense = _context.Expenses
                .Include(e => e.Category)
                .Where(e => e.UserId == userId &&
                            e.Category.Name != "To Cash")
                .Sum(e => (decimal?)e.Amount) ?? 0;

            // Income logic
            var totalIncome = _context.Incomes
                .Where(i => i.UserId == userId)
                .Sum(i => (decimal?)i.Amount) ?? 0;

            var thisMonthIncome = _context.Incomes
                .Where(i => i.IncomeDate.Month == now.Month &&
                            i.IncomeDate.Year == now.Year &&
                            i.UserId == userId)
                .Sum(i => (decimal?)i.Amount) ?? 0;

            var categorySummary = _context.Expenses
                .Include(e => e.Category)
                .Where(e => e.UserId == userId &&
                            e.Category.Name != "To Cash")
                .GroupBy(e => e.Category.Name)
                .Select(g => new MonthlySummaryViewModel
                {
                    CategoryName = g.Key,
                    TotalAmount = g.Sum(x => x.Amount)
                })
                .ToList();

            // Show budgets whose configured period includes today, using spending excluding transfers.
            var budgetSummary = _context.Budgets
                .Include(b => b.Category)
                .Where(b => b.PeriodStart <= now.Date && b.PeriodEnd >= now.Date && b.UserId == userId && b.Category.Name != "To Cash")
                .ToList()
                .Select(b =>
                {
                    var carryover = _budgetCalculations.GetCarryover(b, userId!);
                    return new BudgetStatusViewModel
                    {
                        CategoryName = b.Category?.Name ?? "Unknown",
                        BudgetAmount = b.Amount + carryover,
                        BaseBudgetAmount = b.Amount,
                        CarryoverAmount = carryover,
                        AlertThresholdPercent = b.AlertThresholdPercent,
                        ActualSpent = _budgetCalculations.GetActualSpending(b, userId!)
                    };
                })
                .ToList();

            var vm = new DashboardViewModel
            {
                TotalExpense = totalExpense,
                ThisMonthExpense = thisMonthExpense,
                LastMonthExpense = lastMonthExpense,
                TotalIncome = totalIncome,
                ThisMonthIncome = thisMonthIncome,
                CategorySummary = categorySummary,
                BudgetSummary = budgetSummary,
                DailyExpenses = dailyExpenses,
                Accounts = _context.Accounts.Where(a => a.IsActive && a.UserId == userId).ToList()
            };

            return View(vm);
        }
    }
}

