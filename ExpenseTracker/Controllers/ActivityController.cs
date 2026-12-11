using System.Globalization;
using System.Text;
using ExpenseTracker.Data;
using ExpenseTracker.Models.Entities;
using ExpenseTracker.Models.ViewModels;
using ExpenseTracker.Services;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ExpenseTracker.Controllers
{
    [Authorize]
    public class ActivityController : BaseController
    {
        private const int PageSize = 25;
        private const int MaximumImportBytes = 2 * 1024 * 1024;
        private const int MaximumImportRows = 1000;
        private readonly ApplicationDbContext _context;
        private readonly IMemoryCache _cache;
        private readonly IAccountBalanceService _balances;

        public ActivityController(ApplicationDbContext context, IMemoryCache cache, IAccountBalanceService balances)
        {
            _context = context;
            _cache = cache;
            _balances = balances;
        }

        [HttpGet]
        public IActionResult Index(
            string? type,
            int? accountId,
            DateTime? startDate,
            DateTime? endDate,
            decimal? minimumAmount,
            decimal? maximumAmount,
            string? search,
            int page = 1)
        {
            if (!TryNormalizeFilters(ref type, ref startDate, ref endDate, minimumAmount, maximumAmount, ref page, out var error))
                return BadRequest(error);

            var query = BuildQuery(type, accountId, startDate, endDate, minimumAmount, maximumAmount, search);
            var totalCount = query.Count();
            page = Math.Min(page, Math.Max(1, (int)Math.Ceiling(totalCount / (double)PageSize)));

            var model = new ActivityViewModel
            {
                Items = query.OrderByDescending(row => row.Date)
                    .ThenByDescending(row => row.CreatedOn)
                    .ThenByDescending(row => row.Id)
                    .Skip((page - 1) * PageSize)
                    .Take(PageSize)
                    .ToList(),
                Accounts = _context.Accounts.Where(account => account.UserId == UserId && account.IsActive)
                    .OrderBy(account => account.Name).ToList(),
                ExpenseCategories = _context.Categories.Where(category => category.UserId == UserId && category.IsActive && category.Name != "To Cash")
                    .OrderBy(category => category.Name).ToList(),
                IncomeCategories = _context.IncomeCategories.Where(category => category.UserId == UserId && category.IsActive
                        && category.Name != "Cash" && category.Name != "To Cash")
                    .OrderBy(category => category.Name).ToList(),
                Type = type,
                AccountId = accountId,
                StartDate = startDate,
                EndDate = endDate,
                MinimumAmount = minimumAmount,
                MaximumAmount = maximumAmount,
                Search = search?.Trim(),
                Page = page,
                PageSize = PageSize,
                TotalCount = totalCount,
                ExpenseTotal = query.Where(row => row.Type == "Expense").Sum(row => (decimal?)row.Amount) ?? 0,
                IncomeTotal = query.Where(row => row.Type == "Income").Sum(row => (decimal?)row.Amount) ?? 0
            };

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult BulkUpdate(List<int>? expenseIds, List<int>? incomeIds, int? expenseCategoryId, int? incomeCategoryId, int? accountId)
        {
            expenseIds = (expenseIds ?? new List<int>()).Where(id => id > 0).Distinct().ToList();
            incomeIds = (incomeIds ?? new List<int>()).Where(id => id > 0).Distinct().ToList();
            if (expenseIds.Count + incomeIds.Count > PageSize)
                return BadRequest(new { success = false, message = $"Update no more than {PageSize} transactions at once." });
            if (expenseIds.Count + incomeIds.Count == 0 || (!expenseCategoryId.HasValue && !incomeCategoryId.HasValue && !accountId.HasValue))
                return BadRequest(new { success = false, message = "Select transactions and at least one change to apply." });

            var expenses = _context.Expenses.Include(expense => expense.Category)
                .Where(expense => expense.UserId == UserId && expenseIds.Contains(expense.Id)).ToList();
            var incomes = _context.Incomes.Where(income => income.UserId == UserId && incomeIds.Contains(income.Id)).ToList();
            if (expenses.Count != expenseIds.Count || incomes.Count != incomeIds.Count)
                return BadRequest(new { success = false, message = "One or more selected transactions are no longer available. Refresh the activity list." });
            if ((expenseCategoryId.HasValue && expenses.Count == 0) || (incomeCategoryId.HasValue && incomes.Count == 0))
                return BadRequest(new { success = false, message = "Choose a category that matches the selected transaction type." });

            if (expenseCategoryId.HasValue && !_context.Categories.Any(category => category.Id == expenseCategoryId && category.UserId == UserId
                    && category.IsActive && category.Name != "To Cash"))
                return BadRequest(new { success = false, message = "Choose an active expense category." });
            if (expenseCategoryId.HasValue && expenses.Any(expense => string.Equals(expense.Category.Name, "To Cash", StringComparison.OrdinalIgnoreCase)))
                return BadRequest(new { success = false, message = "Transfer entries cannot be recategorized in bulk. Change their account only, or edit each transfer individually." });
            if (incomeCategoryId.HasValue && !_context.IncomeCategories.Any(category => category.Id == incomeCategoryId && category.UserId == UserId
                    && category.IsActive && category.Name != "Cash" && category.Name != "To Cash"))
                return BadRequest(new { success = false, message = "Choose an active income category." });
            if (accountId.HasValue && !_context.Accounts.Any(account => account.Id == accountId && account.UserId == UserId && account.IsActive))
                return BadRequest(new { success = false, message = "Choose an active account." });

            using var transaction = _context.Database.BeginTransaction();
            try
            {
                foreach (var expense in expenses)
                {
                    if (expenseCategoryId.HasValue) expense.CategoryId = expenseCategoryId.Value;
                    if (accountId.HasValue && expense.AccountId != accountId.Value)
                    {
                        if (expense.AccountId.HasValue) _balances.Adjust(UserId!, expense.AccountId, expense.Amount);
                        _balances.Adjust(UserId!, accountId, -expense.Amount, requireActive: true);
                        expense.AccountId = accountId;
                    }
                }
                foreach (var income in incomes)
                {
                    if (incomeCategoryId.HasValue) income.IncomeCategoryId = incomeCategoryId.Value;
                    if (accountId.HasValue && income.AccountId != accountId.Value)
                    {
                        if (income.AccountId.HasValue) _balances.Adjust(UserId!, income.AccountId, -income.Amount);
                        _balances.Adjust(UserId!, accountId, income.Amount, requireActive: true);
                        income.AccountId = accountId;
                    }
                }
                _context.SaveChanges();
                transaction.Commit();
                return Json(new { success = true, message = $"Updated {expenses.Count + incomes.Count} selected transaction(s)." });
            }
            catch
            {
                transaction.Rollback();
                return StatusCode(500, new { success = false, message = "The selected transactions could not be updated. No changes were saved." });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult QuickEdit(string? type, int id, int? categoryId, int? accountId, DateTime date, string? description)
        {
            if (!string.Equals(type, "Expense", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(type, "Income", StringComparison.OrdinalIgnoreCase))
                return BadRequest(new { success = false, message = "Choose a valid transaction type." });
            type = NormalizeImportType(type);
            description = description?.Trim();
            if (!ModelState.IsValid || date == default || date.Date > DateTime.Today)
                return BadRequest(new { success = false, message = "Choose a valid date no later than today." });
            if (description?.Length > 250)
                return BadRequest(new { success = false, message = "Description must be 250 characters or fewer." });
            var account = accountId.HasValue
                ? _context.Accounts.FirstOrDefault(item => item.Id == accountId.Value && item.UserId == UserId && item.IsActive)
                : null;
            if (accountId.HasValue && account == null) return BadRequest(new { success = false, message = "Choose an active account." });

            using var transaction = _context.Database.BeginTransaction();
            try
            {
                if (type == "Expense")
                {
                    var expense = _context.Expenses.Include(item => item.Category)
                        .FirstOrDefault(item => item.Id == id && item.UserId == UserId);
                    if (expense == null) return NotFound();
                    var isTransfer = string.Equals(expense.Category.Name, "To Cash", StringComparison.OrdinalIgnoreCase);
                    if (isTransfer && categoryId.HasValue && categoryId.Value != expense.CategoryId)
                        return BadRequest(new { success = false, message = "Transfer entries cannot be recategorized here." });
                    if (!isTransfer && categoryId.HasValue && !_context.Categories.Any(category => category.Id == categoryId
                            && category.UserId == UserId && category.IsActive && category.Name != "To Cash"))
                        return BadRequest(new { success = false, message = "Choose an active expense category." });
                    if (accountId.HasValue && expense.AccountId != accountId)
                    {
                        if (expense.AccountId.HasValue) _balances.Adjust(UserId!, expense.AccountId, expense.Amount);
                        _balances.Adjust(UserId!, accountId, -expense.Amount, requireActive: true);
                        expense.AccountId = accountId;
                    }
                    if (!isTransfer && categoryId.HasValue) expense.CategoryId = categoryId.Value;
                    expense.ExpenseDate = date.Date;
                    expense.Description = description;
                }
                else
                {
                    var income = _context.Incomes.FirstOrDefault(item => item.Id == id && item.UserId == UserId);
                    if (income == null) return NotFound();
                    if (categoryId.HasValue && !_context.IncomeCategories.Any(category => category.Id == categoryId
                            && category.UserId == UserId && category.IsActive && category.Name != "Cash" && category.Name != "To Cash"))
                        return BadRequest(new { success = false, message = "Choose an active income category." });
                    if (accountId.HasValue && income.AccountId != accountId)
                    {
                        if (income.AccountId.HasValue) _balances.Adjust(UserId!, income.AccountId, -income.Amount);
                        _balances.Adjust(UserId!, accountId, income.Amount, requireActive: true);
                        income.AccountId = accountId;
                    }
                    if (categoryId.HasValue) income.IncomeCategoryId = categoryId.Value;
                    income.IncomeDate = date.Date;
                    income.Description = description;
                }

                _context.SaveChanges();
                transaction.Commit();
                return Json(new { success = true });
            }
            catch
            {
                transaction.Rollback();
                return StatusCode(500, new { success = false, message = "The transaction could not be updated. No changes were saved." });
            }
        }

        [HttpGet]
        public IActionResult ExportCsv(
            string? type,
            int? accountId,
            DateTime? startDate,
            DateTime? endDate,
            decimal? minimumAmount,
            decimal? maximumAmount,
            string? search)
        {
            var page = 1;
            if (!TryNormalizeFilters(ref type, ref startDate, ref endDate, minimumAmount, maximumAmount, ref page, out var error))
                return BadRequest(error);

            var rows = BuildQuery(type, accountId, startDate, endDate, minimumAmount, maximumAmount, search)
                .OrderByDescending(row => row.Date)
                .ThenByDescending(row => row.CreatedOn)
                .ThenByDescending(row => row.Id)
                .ToList();

            var csv = new StringBuilder();
            csv.AppendLine("Type,Date,Created At,Category,Description,Account,Amount");
            foreach (var row in rows)
            {
                csv.Append(Csv(row.Type)).Append(',')
                    .Append(Csv(row.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))).Append(',')
                    .Append(Csv(row.CreatedOn.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture))).Append(',')
                    .Append(Csv(row.Category)).Append(',')
                    .Append(Csv(row.Description)).Append(',')
                    .Append(Csv(row.AccountName)).Append(',')
                    .Append(row.Amount.ToString("0.00", CultureInfo.InvariantCulture))
                    .AppendLine();
            }

            var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray();
            return File(bytes, "text/csv; charset=utf-8", $"Activity_{DateTime.Today:yyyyMMdd}.csv");
        }

        [HttpGet]
        public IActionResult DownloadImportTemplate(string? type = "Expense")
        {
            type = NormalizeImportType(type);
            using var workbook = new XLWorkbook();
            var sheet = workbook.Worksheets.Add("Transactions");
            var headers = new[] { "Date", "Category", "Description", "Account", "Amount" };
            for (var column = 0; column < headers.Length; column++) sheet.Cell(1, column + 1).Value = headers[column];
            var header = sheet.Range(1, 1, 1, headers.Length);
            header.Style.Font.Bold = true;
            header.Style.Font.FontColor = XLColor.White;
            header.Style.Fill.BackgroundColor = XLColor.FromHtml("#174E54");
            header.Style.Alignment.Indent = 1;
            sheet.SheetView.FreezeRows(1);
            sheet.Column(1).Width = 16;
            sheet.Column(2).Width = 24;
            sheet.Column(3).Width = 36;
            sheet.Column(4).Width = 24;
            sheet.Column(5).Width = 16;
            sheet.Range("A2:A1001").Style.DateFormat.Format = "yyyy-mm-dd";
            sheet.Range("E2:E1001").Style.NumberFormat.Format = "0.00";

            var categoryNames = type == "Expense"
                ? _context.Categories.Where(category => category.UserId == UserId && category.IsActive && category.Name != "To Cash").Select(category => category.Name ?? string.Empty).ToList()
                : _context.IncomeCategories.Where(category => category.UserId == UserId && category.IsActive
                    && category.Name != "Cash" && category.Name != "To Cash").Select(category => category.Name ?? string.Empty).ToList();
            var accountNames = _context.Accounts.Where(account => account.UserId == UserId && account.IsActive)
                .Select(account => account.Name ?? string.Empty).ToList();
            var lists = workbook.Worksheets.Add("Lists");
            lists.Cell("A1").Value = "Categories";
            lists.Cell("B1").Value = "Accounts";
            for (var index = 0; index < categoryNames.Count; index++) lists.Cell(index + 2, 1).Value = categoryNames[index];
            for (var index = 0; index < accountNames.Count; index++) lists.Cell(index + 2, 2).Value = accountNames[index];
            lists.Visibility = XLWorksheetVisibility.VeryHidden;

            var instructions = workbook.Worksheets.Add("Instructions");
            instructions.Cell("A1").Value = $"{type} import template";
            instructions.Cell("A1").Style.Font.Bold = true;
            instructions.Cell("A1").Style.Font.FontSize = 16;
            instructions.Cell("A2").Value = "Fill one transaction per row on the Transactions sheet. Keep the header names unchanged.";
            instructions.Cell("A3").Value = "Date: enter a date in the past or today. Category and Account cells have dropdowns for your active items.";
            instructions.Cell("A4").Value = "Description is optional (250 characters maximum). Amount must be greater than zero and have no more than two decimal places.";
            instructions.Cell("A5").Value = "Rows matching existing transactions are flagged as duplicates during preview and will not be imported.";
            instructions.Column(1).Width = 112;
            instructions.Rows(2, 5).Style.Alignment.WrapText = true;
            instructions.Rows(2, 5).Height = 32;

            if (categoryNames.Count > 0)
            {
                workbook.DefinedNames.Add("CategoryOptions", lists.Range(2, 1, categoryNames.Count + 1, 1));
                sheet.Range("B2:B1001").CreateDataValidation().List("CategoryOptions");
            }
            if (accountNames.Count > 0)
            {
                workbook.DefinedNames.Add("AccountOptions", lists.Range(2, 2, accountNames.Count + 1, 2));
                sheet.Range("D2:D1001").CreateDataValidation().List("AccountOptions");
            }

            using var stream = new MemoryStream();
            workbook.SaveAs(stream);
            return File(stream.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"{type}_Import_Template.xlsx");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(MaximumImportBytes + 1024 * 1024)]
        public IActionResult PreviewImport(IFormFile? file, string? type)
        {
            var model = new ActivityImportViewModel { Type = NormalizeImportType(type) };
            if (file == null || file.Length == 0 || file.Length > MaximumImportBytes
                || !string.Equals(Path.GetExtension(file.FileName), ".xlsx", StringComparison.OrdinalIgnoreCase))
            {
                model.Message = "Choose a non-empty .xlsx Excel file smaller than 2 MB.";
                return PartialView("_ImportPreview", model);
            }

            IXLWorksheet worksheet;
            IXLRange? usedRange;
            XLWorkbook? importWorkbook = null;
            try
            {
                importWorkbook = new XLWorkbook(file.OpenReadStream());
                worksheet = importWorkbook.Worksheets.FirstOrDefault(sheet => sheet.Name == "Transactions") ?? importWorkbook.Worksheet(1);
                usedRange = worksheet.RangeUsed();
            }
            catch (Exception)
            {
                importWorkbook?.Dispose();
                model.Message = "This Excel file could not be read. Use the provided .xlsx template and try again.";
                return PartialView("_ImportPreview", model);
            }
            using var workbookLifetime = importWorkbook!;

            if (usedRange == null || usedRange.LastRow().RowNumber() < 2)
            {
                model.Message = "The Transactions sheet needs the template headers and at least one data row.";
                return PartialView("_ImportPreview", model);
            }
            var lastRow = usedRange.LastRow().RowNumber();
            if (lastRow - 1 > MaximumImportRows)
            {
                model.Message = $"An Excel file can contain at most {MaximumImportRows} data rows.";
                return PartialView("_ImportPreview", model);
            }

            var headers = worksheet.Row(1).CellsUsed().Select(cell => (Name: cell.GetString().Trim(), Index: cell.Address.ColumnNumber))
                .GroupBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.First().Index, StringComparer.OrdinalIgnoreCase);
            if (!headers.TryGetValue("Date", out var dateIndex)
                || !headers.TryGetValue("Category", out var categoryIndex)
                || !headers.TryGetValue("Account", out var accountIndex)
                || !headers.TryGetValue("Amount", out var amountIndex))
            {
                model.Message = "Required columns are Date, Category, Account, and Amount. Description is optional. Download the template to get the accepted columns.";
                return PartialView("_ImportPreview", model);
            }
            headers.TryGetValue("Description", out var descriptionIndex);
            var hasDescription = headers.ContainsKey("Description");
            var categories = model.Type == "Expense"
                ? _context.Categories.Where(category => category.UserId == UserId && category.IsActive && category.Name != "To Cash")
                    .Select(category => new { category.Id, category.Name }).ToList()
                    .ToDictionary(category => category.Name, category => category.Id, StringComparer.OrdinalIgnoreCase)
                : _context.IncomeCategories.Where(category => category.UserId == UserId && category.IsActive
                        && category.Name != "Cash" && category.Name != "To Cash")
                    .Select(category => new { category.Id, category.Name }).ToList()
                    .ToDictionary(category => category.Name ?? string.Empty, category => category.Id, StringComparer.OrdinalIgnoreCase);
            var accounts = _context.Accounts.Where(account => account.UserId == UserId && account.IsActive)
                .Select(account => new { account.Id, account.Name }).ToList()
                .ToDictionary(account => account.Name ?? string.Empty, account => account.Id, StringComparer.OrdinalIgnoreCase);

            for (var rowNumber = 2; rowNumber <= lastRow; rowNumber++)
            {
                var cells = worksheet.Row(rowNumber);
                if (cells.CellsUsed().All(cell => cell.IsEmpty())) continue;
                var row = new ActivityImportRowViewModel { RowNumber = rowNumber };
                var issues = new List<string>();
                var dateCell = cells.Cell(dateIndex);
                var parsedDate = dateCell.TryGetValue<DateTime>(out var excelDate)
                    ? excelDate.Date
                    : DateTime.TryParseExact(dateCell.GetString().Trim(), new[] { "yyyy-MM-dd", "yyyy-MM-dd HH:mm:ss", "dd MMM yyyy" },
                        CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var textDate) ? textDate.Date : (DateTime?)null;
                if (!parsedDate.HasValue)
                    issues.Add("Date is invalid.");
                else
                {
                    row.Date = parsedDate.Value;
                    if (row.Date > DateTime.Today) issues.Add("Future dates are not allowed.");
                }
                row.Category = cells.Cell(categoryIndex).GetString().Trim();
                row.Account = cells.Cell(accountIndex).GetString().Trim();
                row.Description = hasDescription ? cells.Cell(descriptionIndex).GetString().Trim() : null;
                if (row.Description?.Length > 250) issues.Add("Description must be 250 characters or fewer.");
                if (row.Category.Length == 0 || !categories.TryGetValue(row.Category, out var categoryId))
                    issues.Add("Category does not match an active category in your account.");
                else row.CategoryId = categoryId;
                if (row.Account.Length == 0 || !accounts.TryGetValue(row.Account, out var accountId))
                    issues.Add("Account does not match an active account in your account.");
                else row.AccountId = accountId;
                var amountCell = cells.Cell(amountIndex);
                var hasAmount = amountCell.TryGetValue<decimal>(out var numericAmount)
                    || decimal.TryParse(amountCell.GetString().Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out numericAmount);
                if (!hasAmount
                    || numericAmount <= 0 || numericAmount > 99999999.99m || decimal.Round(numericAmount, 2) != numericAmount)
                    issues.Add("Amount must be greater than zero with no more than two decimal places.");
                else row.Amount = numericAmount;

                if (issues.Count > 0)
                {
                    row.Status = "Invalid";
                    row.Issue = string.Join(" ", issues);
                }
                model.Rows.Add(row);
            }

            MarkDuplicates(model);
            model.FileName = Path.GetFileName(file.FileName);
            model.Token = WebEncoders.Base64UrlEncode(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
            _cache.Set(ImportCacheKey(model.Token), new PendingImport(UserId!, model.Type,
                model.Rows.Where(row => row.Status == "Ready").ToList()), TimeSpan.FromMinutes(20));
            return PartialView("_ImportPreview", model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult CommitImport(string? token)
        {
            if (string.IsNullOrWhiteSpace(token) || !_cache.TryGetValue<PendingImport>(ImportCacheKey(token), out var pending)
                || pending == null || pending.UserId != UserId)
            {
                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                    return BadRequest(new { success = false, message = "This import preview expired. Upload the Excel file again." });
                TempData["ErrorMessage"] = "This import preview expired. Upload the Excel file again.";
                return RedirectToAction(nameof(Index));
            }

            var rows = pending.Rows.Where(row => row.CategoryId.HasValue && row.AccountId.HasValue
                && row.Date <= DateTime.Today && row.Amount > 0).ToList();
            var ids = rows.Select(row => row.CategoryId!.Value).Distinct().ToList();
            var accountIds = rows.Select(row => row.AccountId!.Value).Distinct().ToList();
            var activeCategoryIds = pending.Type == "Expense"
                ? _context.Categories.Where(category => category.UserId == UserId && category.IsActive && category.Name != "To Cash" && ids.Contains(category.Id)).Select(category => category.Id).ToHashSet()
                : _context.IncomeCategories.Where(category => category.UserId == UserId && category.IsActive
                    && category.Name != "Cash" && category.Name != "To Cash" && ids.Contains(category.Id)).Select(category => category.Id).ToHashSet();
            var activeAccountIds = _context.Accounts.Where(account => account.UserId == UserId && account.IsActive && accountIds.Contains(account.Id))
                .Select(account => account.Id).ToHashSet();
            var duplicateKeys = GetExistingDuplicateKeys(pending.Type, rows);

            var created = 0;
            var batchId = Guid.NewGuid();
            using var transaction = _context.Database.BeginTransaction();
            try
            {
                foreach (var row in rows)
                {
                    if (!activeCategoryIds.Contains(row.CategoryId!.Value) || !activeAccountIds.Contains(row.AccountId!.Value)) continue;
                    if (!duplicateKeys.Add(DuplicateKey(row))) continue;

                    if (pending.Type == "Expense")
                    {
                        _context.Expenses.Add(new Expense
                        {
                            CategoryId = row.CategoryId.Value, AccountId = row.AccountId.Value,
                            Amount = row.Amount, ExpenseDate = row.Date, Description = row.Description,
                            UserId = UserId, CreatedOn = DateTime.Now, ImportBatchId = batchId
                        });
                        _balances.Adjust(UserId!, row.AccountId, -row.Amount, requireActive: true);
                    }
                    else
                    {
                        _context.Incomes.Add(new Income
                        {
                            IncomeCategoryId = row.CategoryId.Value, AccountId = row.AccountId.Value,
                            Amount = row.Amount, IncomeDate = row.Date, Description = row.Description,
                            UserId = UserId, CreatedOn = DateTime.Now, ImportBatchId = batchId
                        });
                        _balances.Adjust(UserId!, row.AccountId, row.Amount, requireActive: true);
                    }
                    created++;
                }
                if (created > 0)
                    _context.TransactionImportBatches.Add(new TransactionImportBatch
                    {
                        Id = batchId, Type = pending.Type, ImportedCount = created, CreatedOn = DateTime.Now, UserId = UserId!
                    });
                _context.SaveChanges();
                transaction.Commit();
                _cache.Remove(ImportCacheKey(token));
                var message = $"Imported {created} {pending.Type.ToLowerInvariant()} transaction(s). Existing duplicates and unavailable references were skipped.";
                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                    return Json(new { success = true, message, redirectUrl = Url.Action(nameof(Index)) });
                TempData["SuccessMessage"] = message;
                return RedirectToAction(nameof(Index));
            }
            catch
            {
                transaction.Rollback();
                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                    return BadRequest(new { success = false, message = "The import could not be saved. No transactions were imported; review your data and try again." });
                TempData["ErrorMessage"] = "The import could not be saved. No transactions were imported; review your data and try again.";
                return RedirectToAction(nameof(Index));
            }
        }

        private void MarkDuplicates(ActivityImportViewModel model)
        {
            var readyRows = model.Rows.Where(row => row.Status == "Ready").ToList();
            var seen = GetExistingDuplicateKeys(model.Type, readyRows);
            foreach (var row in model.Rows.Where(row => row.Status == "Ready"))
            {
                if (!seen.Add(DuplicateKey(row)))
                {
                    row.Status = "Duplicate";
                    row.Issue = "A matching transaction already exists or appears more than once in this file.";
                }
            }
        }

        private HashSet<string> GetExistingDuplicateKeys(string type, List<ActivityImportRowViewModel> rows)
        {
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (rows.Count == 0) return keys;
            var categoryIds = rows.Select(row => row.CategoryId!.Value).Distinct().ToList();
            var accountIds = rows.Select(row => row.AccountId!.Value).Distinct().ToList();
            var minDate = rows.Min(row => row.Date);
            var maxDate = rows.Max(row => row.Date);
            if (type == "Expense")
            {
                var existing = _context.Expenses.Where(expense => expense.UserId == UserId && categoryIds.Contains(expense.CategoryId)
                        && expense.AccountId.HasValue && accountIds.Contains(expense.AccountId.Value)
                        && expense.ExpenseDate >= minDate && expense.ExpenseDate <= maxDate)
                    .Select(expense => new { expense.ExpenseDate, expense.CategoryId, expense.AccountId, expense.Amount, expense.Description })
                    .ToList();
                foreach (var expense in existing)
                    keys.Add(DuplicateKey(expense.ExpenseDate.Date, expense.CategoryId, expense.AccountId, expense.Amount, expense.Description));
            }
            else
            {
                var existing = _context.Incomes.Where(income => income.UserId == UserId && categoryIds.Contains(income.IncomeCategoryId)
                        && income.AccountId.HasValue && accountIds.Contains(income.AccountId.Value)
                        && income.IncomeDate >= minDate && income.IncomeDate <= maxDate)
                    .Select(income => new { income.IncomeDate, income.IncomeCategoryId, income.AccountId, income.Amount, income.Description })
                    .ToList();
                foreach (var income in existing)
                    keys.Add(DuplicateKey(income.IncomeDate.Date, income.IncomeCategoryId, income.AccountId, income.Amount, income.Description));
            }
            return keys;
        }

        private static string DuplicateKey(ActivityImportRowViewModel row) =>
            DuplicateKey(row.Date, row.CategoryId!.Value, row.AccountId, row.Amount, row.Description);

        private static string DuplicateKey(DateTime date, int categoryId, int? accountId, decimal amount, string? description) =>
            $"{date:yyyy-MM-dd}|{categoryId}|{accountId}|{amount.ToString(CultureInfo.InvariantCulture)}|{description?.Trim()}";

        private static string NormalizeImportType(string? type) =>
            string.Equals(type, "Income", StringComparison.OrdinalIgnoreCase) ? "Income" : "Expense";

        private static string ImportCacheKey(string token) => $"activity-import:{token}";

        [HttpGet]
        public IActionResult ImportHistory()
        {
            var batches = _context.TransactionImportBatches.Where(batch => batch.UserId == UserId)
                .OrderByDescending(batch => batch.CreatedOn).ToList();
            return View(batches);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult UndoImport(Guid id)
        {
            var batch = _context.TransactionImportBatches.FirstOrDefault(item => item.Id == id && item.UserId == UserId);
            if (batch == null) return NotFound();
            if (batch.UndoneOn.HasValue)
            {
                TempData["ErrorMessage"] = "This import has already been undone.";
                return RedirectToAction(nameof(ImportHistory));
            }

            using var transaction = _context.Database.BeginTransaction();
            try
            {
                var expenses = _context.Expenses.Where(expense => expense.ImportBatchId == id && expense.UserId == UserId).ToList();
                var incomes = _context.Incomes.Where(income => income.ImportBatchId == id && income.UserId == UserId).ToList();
                foreach (var expense in expenses)
                    if (expense.AccountId.HasValue) _balances.Adjust(UserId!, expense.AccountId, expense.Amount);
                foreach (var income in incomes)
                    if (income.AccountId.HasValue) _balances.Adjust(UserId!, income.AccountId, -income.Amount);
                _context.Expenses.RemoveRange(expenses);
                _context.Incomes.RemoveRange(incomes);
                batch.UndoneOn = DateTime.Now;
                _context.SaveChanges();
                transaction.Commit();
                TempData["SuccessMessage"] = $"Import undone. Removed {expenses.Count + incomes.Count} imported transaction(s) and reversed their account balance effects.";
            }
            catch
            {
                transaction.Rollback();
                TempData["ErrorMessage"] = "Could not undo this import. No changes were saved.";
            }
            return RedirectToAction(nameof(ImportHistory));
        }

        private sealed record PendingImport(string UserId, string Type, List<ActivityImportRowViewModel> Rows);

        private IQueryable<ActivityRowViewModel> BuildQuery(
            string? type,
            int? accountId,
            DateTime? startDate,
            DateTime? endDate,
            decimal? minimumAmount,
            decimal? maximumAmount,
            string? search)
        {
            var expenses = _context.Expenses
                .Where(expense => expense.UserId == UserId)
                .Select(expense => new ActivityRowViewModel
                {
                    Id = expense.Id,
                    Type = "Expense",
                    Date = expense.ExpenseDate,
                    CreatedOn = expense.CreatedOn,
                    Category = expense.Category.Name,
                    CategoryId = expense.CategoryId,
                    Description = expense.Description,
                    AccountName = expense.Account == null ? null : expense.Account.Name,
                    AccountId = expense.AccountId,
                    Amount = expense.Amount
                });

            var incomes = _context.Incomes
                .Where(income => income.UserId == UserId)
                .Select(income => new ActivityRowViewModel
                {
                    Id = income.Id,
                    Type = "Income",
                    Date = income.IncomeDate,
                    CreatedOn = income.CreatedOn,
                    Category = income.IncomeCategory == null ? "Uncategorized" : income.IncomeCategory.Name ?? "Uncategorized",
                    CategoryId = income.IncomeCategoryId,
                    Description = income.Description,
                    AccountName = income.Account == null ? null : income.Account.Name,
                    AccountId = income.AccountId,
                    Amount = income.Amount
                });

            var query = expenses.Concat(incomes);
            if (!string.IsNullOrWhiteSpace(type)) query = query.Where(row => row.Type == type);
            if (accountId.HasValue) query = query.Where(row => row.AccountId == accountId.Value);
            if (startDate.HasValue) query = query.Where(row => row.Date >= startDate.Value);
            if (endDate.HasValue) query = query.Where(row => row.Date < endDate.Value.Date.AddDays(1));
            if (minimumAmount.HasValue) query = query.Where(row => row.Amount >= minimumAmount.Value);
            if (maximumAmount.HasValue) query = query.Where(row => row.Amount <= maximumAmount.Value);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                query = query.Where(row => row.Category.Contains(term)
                    || (row.Description != null && row.Description.Contains(term))
                    || (row.AccountName != null && row.AccountName.Contains(term)));
            }
            return query;
        }

        private static bool TryNormalizeFilters(
            ref string? type,
            ref DateTime? startDate,
            ref DateTime? endDate,
            decimal? minimumAmount,
            decimal? maximumAmount,
            ref int page,
            out string error)
        {
            error = string.Empty;
            type = type?.Trim();
            if (!string.Equals(type, "Expense", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(type, "Income", StringComparison.OrdinalIgnoreCase))
                type = null;
            else
                type = string.Equals(type, "Income", StringComparison.OrdinalIgnoreCase) ? "Income" : "Expense";

            if (startDate.HasValue) startDate = startDate.Value.Date;
            if (endDate.HasValue) endDate = endDate.Value.Date;
            if (startDate.HasValue && endDate.HasValue && startDate.Value > endDate.Value)
            {
                error = "The start date must be on or before the end date.";
                return false;
            }
            if (minimumAmount < 0 || maximumAmount < 0)
            {
                error = "Amount filters cannot be negative.";
                return false;
            }
            if (minimumAmount.HasValue && maximumAmount.HasValue && minimumAmount > maximumAmount)
            {
                error = "Minimum amount must be less than or equal to maximum amount.";
                return false;
            }
            page = Math.Max(1, page);
            return true;
        }

        private static string Csv(string? value)
        {
            value ??= string.Empty;
            if (value.Length > 0 && "=+-@\t\r".Contains(value[0])) value = "'" + value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
    }
}
