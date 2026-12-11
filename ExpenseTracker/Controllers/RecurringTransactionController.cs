using ExpenseTracker.Data;
using ExpenseTracker.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace ExpenseTracker.Controllers
{
    [Authorize]
    public class RecurringTransactionController : BaseController
    {
        private readonly ApplicationDbContext _context;

        public RecurringTransactionController(ApplicationDbContext context)
        {
            _context = context;
        }

        public IActionResult Index()
        {
            var transactions = _context.RecurringTransactions
                .Include(r => r.Account)
                .Where(r => r.UserId == UserId)
                .ToList();
            ViewBag.AccountList = new SelectList(_context.Accounts.Where(a => a.IsActive && a.UserId == UserId), "Id", "Name");
            ViewBag.ExpenseCategoryList = new SelectList(_context.Categories.Where(c => c.IsActive && c.UserId == UserId), "Id", "Name");
            ViewBag.IncomeCategoryList = new SelectList(_context.IncomeCategories.Where(c => c.IsActive && c.UserId == UserId), "Id", "Name");
            return View(transactions);
        }

        public IActionResult Create()
        {
            ViewBag.AccountList = new SelectList(_context.Accounts.Where(a => a.IsActive && a.UserId == UserId), "Id", "Name");
            // For simplicity, we'll use existing categories for now
            ViewBag.ExpenseCategoryList = new SelectList(_context.Categories.Where(c => c.IsActive && c.UserId == UserId), "Id", "Name");
            ViewBag.IncomeCategoryList = new SelectList(_context.IncomeCategories.Where(c => c.IsActive && c.UserId == UserId), "Id", "Name");
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Create(RecurringTransaction transaction, int? ExpenseCategoryId, int? IncomeCategoryId)
        {
            transaction.Id = 0;
            var account = _context.Accounts.FirstOrDefault(a => a.Id == transaction.AccountId && a.UserId == UserId && a.IsActive);
            if (account == null)
                ModelState.AddModelError(nameof(transaction.AccountId), "Select an active account that belongs to you.");

            if (transaction.Type == TransactionType.Expense)
            {
                if (!ExpenseCategoryId.HasValue || !_context.Categories.Any(c => c.Id == ExpenseCategoryId.Value && c.UserId == UserId && c.IsActive))
                    ModelState.AddModelError(nameof(ExpenseCategoryId), "Select an active expense category that belongs to you.");
            }
            else if (transaction.Type == TransactionType.Income)
            {
                if (!IncomeCategoryId.HasValue || !_context.IncomeCategories.Any(c => c.Id == IncomeCategoryId.Value && c.UserId == UserId && c.IsActive))
                    ModelState.AddModelError(nameof(IncomeCategoryId), "Select an active income category that belongs to you.");
            }
            else
            {
                ModelState.AddModelError(nameof(transaction.Type), "Select a valid recurring transaction type.");
            }

            if (transaction.Amount <= 0)
                ModelState.AddModelError(nameof(transaction.Amount), "The amount must be greater than zero.");
            if (transaction.StartDate == default)
                ModelState.AddModelError(nameof(transaction.StartDate), "Select a start date.");
            else if (transaction.StartDate.Date > DateTime.Today)
                ModelState.AddModelError(nameof(transaction.StartDate), "Start date cannot be in the future.");
            if (transaction.EndDate.HasValue && transaction.EndDate.Value.Date < transaction.StartDate.Date)
                ModelState.AddModelError(nameof(transaction.EndDate), "The end date must be on or after the start date.");

            if (Request.Headers.XRequestedWith == "XMLHttpRequest" && !ModelState.IsValid)
                return BadRequest(string.Join(" ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage)));
            if (ModelState.IsValid)
            {
                transaction.UserId = UserId;
                transaction.CategoryId = transaction.Type == TransactionType.Expense ? (ExpenseCategoryId ?? 0) : (IncomeCategoryId ?? 0);
                
                _context.RecurringTransactions.Add(transaction);
                _context.SaveChanges();
                TempData["SuccessMessage"] = "Automation rule set up successfully!";
                return RedirectToAction(nameof(Index));
            }

            ViewBag.AccountList = new SelectList(_context.Accounts.Where(a => a.IsActive && a.UserId == UserId), "Id", "Name", transaction.AccountId);
            ViewBag.ExpenseCategoryList = new SelectList(_context.Categories.Where(c => c.IsActive && c.UserId == UserId), "Id", "Name");
            ViewBag.IncomeCategoryList = new SelectList(_context.IncomeCategories.Where(c => c.IsActive && c.UserId == UserId), "Id", "Name");
            return View(transaction);
        }

        public IActionResult Delete(int id)
        {
            var transaction = _context.RecurringTransactions.FirstOrDefault(r => r.Id == id && r.UserId == UserId);
            if (transaction != null)
            {
                try
                {
                    _context.RecurringTransactions.Remove(transaction);
                    _context.SaveChanges();
                    TempData["DeleteMessage"] = "Automation rule deleted successfully!";
                }
                catch
                {
                    TempData["ErrorMessage"] = "Failed to delete automation rule.";
                }
            }
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Toggle(int id)
        {
            var transaction = _context.RecurringTransactions.FirstOrDefault(r => r.Id == id && r.UserId == UserId);
            if (transaction == null) return NotFound();
            transaction.IsActive = !transaction.IsActive;
            _context.SaveChanges();
            return RedirectToAction(nameof(Index));
        }
    }
}
