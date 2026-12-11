using ExpenseTracker.Data;
using ExpenseTracker.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Linq;
using ExpenseTracker.Services;
using ExpenseTracker.Models.ViewModels;

namespace ExpenseTracker.Controllers
{
    [Authorize]
    public class WalletController : BaseController
    {
        private const int ActivityPageSize = 50;
        private readonly ApplicationDbContext _context;
        private readonly IAccountBalanceService _balances;

        public WalletController(ApplicationDbContext context, IAccountBalanceService balances)
        {
            _context = context;
            _balances = balances;
        }

        // GET: Account
        public IActionResult Index()
        {
            var accounts = _context.Accounts.Where(a => a.UserId == UserId).ToList();
            return View(accounts);
        }

        [HttpGet]
        public IActionResult Activity(int id, int page = 1)
        {
            var account = _context.Accounts.FirstOrDefault(item => item.Id == id && item.UserId == UserId);
            if (account == null) return NotFound();
            var rows = BuildActivityRows(account);
            var totalCount = rows.Count;
            page = Math.Clamp(page, 1, Math.Max(1, (int)Math.Ceiling(totalCount / (double)ActivityPageSize)));
            return View(new AccountActivityViewModel
            {
                Account = account,
                CalculatedBalance = rows.Sum(row => row.Amount),
                Rows = rows.OrderByDescending(row => row.Date).ThenByDescending(row => row.CreatedOn)
                    .Skip((page - 1) * ActivityPageSize).Take(ActivityPageSize).ToList(),
                Reconciliations = _context.AccountReconciliations.Where(item => item.AccountId == id && item.UserId == UserId)
                    .OrderByDescending(item => item.CreatedOn).Take(10).ToList(),
                Page = page,
                PageSize = ActivityPageSize,
                TotalCount = totalCount
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Reconcile(int id, decimal actualBalance, string? reason)
        {
            if (!ModelState.IsValid)
                return BadRequest(new { success = false, message = "Enter a valid balance and a reconciliation reason." });
            reason = reason?.Trim();
            if (string.IsNullOrWhiteSpace(reason) || reason.Length > 250)
                return BadRequest(new { success = false, message = "Enter a reconciliation reason (up to 250 characters)." });
            if (decimal.Round(actualBalance, 2) != actualBalance || actualBalance > 9999999999999999m || actualBalance < -9999999999999999m)
                return BadRequest(new { success = false, message = "Enter a valid balance with no more than two decimal places." });

            var account = _context.Accounts.FirstOrDefault(item => item.Id == id && item.UserId == UserId);
            if (account == null) return NotFound();

            using var transaction = _context.Database.BeginTransaction();
            try
            {
                var calculatedBalance = BuildActivityRows(account).Sum(row => row.Amount);
                var now = DateTime.Now;
                _context.AccountReconciliations.Add(new AccountReconciliation
                {
                    AccountId = account.Id,
                    UserId = UserId!,
                    CalculatedBalance = calculatedBalance,
                    ActualBalance = actualBalance,
                    Adjustment = actualBalance - calculatedBalance,
                    Reason = reason,
                    CreatedOn = now
                });
                account.CurrentBalance = actualBalance;
                _context.SaveChanges();
                transaction.Commit();
                TempData["SuccessMessage"] = "Account reconciled. The adjustment and reason were recorded in account history.";
                return Json(new { success = true, redirectUrl = Url.Action(nameof(Activity), new { id }) });
            }
            catch
            {
                transaction.Rollback();
                return StatusCode(500, new { success = false, message = "Reconciliation failed. No account changes were saved." });
            }
        }

        private List<AccountActivityRowViewModel> BuildActivityRows(Account account)
        {
            var rows = new List<AccountActivityRowViewModel>
            {
                new() { Date = account.CreatedOn, CreatedOn = account.CreatedOn, Type = "Opening balance", Description = "Account starting balance", Amount = account.InitialBalance }
            };

            var expenses = _context.Expenses.Include(expense => expense.Category)
                .Where(expense => expense.UserId == UserId && expense.AccountId == account.Id).ToList();
            rows.AddRange(expenses.Select(expense => new AccountActivityRowViewModel
                {
                    Date = expense.ExpenseDate,
                    CreatedOn = expense.CreatedOn,
                    Type = string.Equals(expense.Category.Name, "To Cash", StringComparison.OrdinalIgnoreCase) ? "Transfer out" : "Expense",
                    Description = string.Equals(expense.Category.Name, "To Cash", StringComparison.OrdinalIgnoreCase)
                        ? "Transfer to cash" + (string.IsNullOrWhiteSpace(expense.Description) ? string.Empty : $" · {expense.Description}")
                        : expense.Category.Name + (string.IsNullOrWhiteSpace(expense.Description) ? string.Empty : $" · {expense.Description}"),
                    Amount = -expense.Amount
                }));

            var incomes = _context.Incomes.Include(income => income.IncomeCategory)
                .Where(income => income.UserId == UserId && income.AccountId == account.Id).ToList();
            rows.AddRange(incomes.Select(income => new AccountActivityRowViewModel
                {
                    Date = income.IncomeDate,
                    CreatedOn = income.CreatedOn,
                    Type = "Income",
                    Description = (income.IncomeCategory == null ? "Income" : income.IncomeCategory.Name ?? "Income")
                        + (string.IsNullOrWhiteSpace(income.Description) ? string.Empty : $" · {income.Description}"),
                    Amount = income.Amount
                }));

            var cashAccountId = _context.Accounts.Where(item => item.UserId == UserId && item.Type == AccountType.Cash)
                .OrderBy(item => item.Id).Select(item => (int?)item.Id).FirstOrDefault();
            if (cashAccountId == account.Id)
            {
                var transfers = _context.Expenses.Include(expense => expense.Account).Include(expense => expense.Category)
                    .Where(expense => expense.UserId == UserId && expense.Category.Name.ToLower() == "to cash").ToList();
                rows.AddRange(transfers.Select(expense => new AccountActivityRowViewModel
                    {
                        Date = expense.ExpenseDate,
                        CreatedOn = expense.CreatedOn,
                        Type = "Transfer in",
                        Description = "Transfer from " + (expense.Account == null ? "account" : expense.Account.Name ?? "account"),
                        Amount = expense.Amount
                    }));
            }

            var obligations = _context.TrackedObligations
                .Where(item => item.UserId == UserId && item.OpeningAccountId == account.Id)
                .ToList();
            rows.AddRange(obligations.Select(item => new AccountActivityRowViewModel
            {
                Date = item.CreatedOn,
                CreatedOn = item.CreatedOn,
                Type = item.Kind == ObligationKind.Debt ? "Debt received" : "Money lent",
                Description = (item.Kind == ObligationKind.Debt ? "Borrowed from " : "Lent to ") + item.Counterparty,
                Amount = item.Kind == ObligationKind.Debt ? item.Principal : -item.Principal
            }));

            var obligationPayments = _context.ObligationPayments
                .Include(payment => payment.TrackedObligation)
                .Where(payment => payment.UserId == UserId && payment.AccountId == account.Id)
                .ToList();
            rows.AddRange(obligationPayments.Select(payment => new AccountActivityRowViewModel
            {
                Date = payment.PaymentDate,
                CreatedOn = payment.CreatedOn,
                Type = payment.TrackedObligation.Kind == ObligationKind.Debt ? "Debt repayment" : "Lent repayment",
                Description = (payment.TrackedObligation.Kind == ObligationKind.Debt ? "Paid to " : "Received from ") + payment.TrackedObligation.Counterparty,
                Amount = payment.TrackedObligation.Kind == ObligationKind.Debt ? -payment.Amount : payment.Amount
            }));

            var reconciliations = _context.AccountReconciliations.Where(item => item.AccountId == account.Id && item.UserId == UserId).ToList();
            rows.AddRange(reconciliations.Select(item => new AccountActivityRowViewModel
                {
                    Date = item.CreatedOn,
                    CreatedOn = item.CreatedOn,
                    Type = "Reconciliation",
                    Description = item.Reason,
                    Amount = item.Adjustment
                }));
            return rows;
        }

        // POST: Account/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Create(Account account)
        {
            if (ModelState.IsValid)
            {
                account.Id = 0;
                account.UserId = UserId;
                account.CurrentBalance = account.InitialBalance;
                account.CreatedOn = DateTime.Now;
                _context.Accounts.Add(account);

                var hasToCashCategory = _context.Categories
                    .Any(c => c.UserId == UserId && c.Name.ToLower() == "to cash");
                if (!hasToCashCategory)
                {
                    _context.Categories.Add(new Category
                    {
                        Name = "To Cash",
                        Icon = "arrow-left-right",
                        Color = "#8B5CF6",
                        IsActive = true,
                        UserId = UserId
                    });
                }

                _context.SaveChanges();
                TempData["SuccessMessage"] = "Account created successfully!";

                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                {
                    return Json(new { success = true, redirectUrl = Url.Action(nameof(Index)) });
                }
                return RedirectToAction(nameof(Index));
            }

            if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            {
                var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage);
                return Json(new { success = false, errors });
            }
            return View(account);
        }

        // POST: Account/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Edit(Account account)
        {
            if (ModelState.IsValid)
            {
                var existingAccount = _context.Accounts.FirstOrDefault(a => a.Id == account.Id && a.UserId == UserId);
                if (existingAccount == null) return NotFound();

                decimal balanceDiff = account.InitialBalance - existingAccount.InitialBalance;
                _balances.Adjust(UserId!, existingAccount.Id, balanceDiff);
                existingAccount.Name = account.Name;
                existingAccount.Type = account.Type;
                existingAccount.InitialBalance = account.InitialBalance;
                existingAccount.IsActive = account.IsActive;
                _context.SaveChanges();
                TempData["SuccessMessage"] = "Account updated successfully!";

                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                {
                    return Json(new { success = true, redirectUrl = Url.Action(nameof(Index)) });
                }
                return RedirectToAction(nameof(Index));
            }

            if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            {
                var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage);
                return Json(new { success = false, errors });
            }
            return View(account);
        }

        // GET: Account/Delete/5
        public IActionResult Delete(int id)
        {
            var account = _context.Accounts.Include(a => a.Expenses).Include(a => a.Incomes).FirstOrDefault(a => a.Id == id && a.UserId == UserId);
            if (account == null) return NotFound();

            if ((account.Expenses?.Any() ?? false) || (account.Incomes?.Any() ?? false)
                || _context.RecurringTransactions.Any(rule => rule.AccountId == account.Id && rule.UserId == UserId)
                || _context.AccountReconciliations.Any(item => item.AccountId == account.Id && item.UserId == UserId))
            {
                TempData["ErrorMessage"] = "Cannot delete account with existing transactions.";
                return RedirectToAction(nameof(Index));
            }

            try
            {
                _context.Accounts.Remove(account);
                _context.SaveChanges();
                TempData["DeleteMessage"] = "Account deleted successfully!";
            }
            catch
            {
                TempData["ErrorMessage"] = "Failed to delete account.";
            }
            return RedirectToAction(nameof(Index));
        }
    }
}
