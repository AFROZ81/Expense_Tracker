using ExpenseTracker.Data;
using ExpenseTracker.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using ExpenseTracker.Services;

namespace ExpenseTracker.Controllers
{
    [Authorize]
    public class IncomeController : BaseController
    {
        private readonly ApplicationDbContext _context;
        private readonly IAccountBalanceService _balances;

        public IncomeController(ApplicationDbContext context, IAccountBalanceService balances)
        {
            _context = context;
            _balances = balances;
        }

        public IActionResult Index()
        {
            var incomes = _context.Incomes
                .Include(i => i.IncomeCategory)
                .Include(i => i.Account)
                .Where(i => i.UserId == UserId)
                .OrderByDescending(i => i.IncomeDate)
                .ToList();

            var incomeCategories = _context.IncomeCategories
                .Where(c => c.IsActive && c.UserId == UserId)
                .ToList();
            var usableIncomeCategories = incomeCategories
                .Where(c => !string.Equals(c.Name?.Trim(), "Cash", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(c.Name?.Trim(), "To Cash", StringComparison.OrdinalIgnoreCase))
                .ToList();
            var accounts = _context.Accounts
                .Where(a => a.IsActive && a.UserId == UserId)
                .ToList();

            ViewBag.HasIncomeCategory = usableIncomeCategories.Count > 0;
            ViewBag.HasIncomeAccount = accounts.Count > 0;
            ViewBag.IncomeCategoryList = usableIncomeCategories
                .Select(c => new SelectListItem { Value = c.Id.ToString(), Text = c.Name })
                .ToList();
            ViewBag.AccountList = accounts
                .Select(a => new SelectListItem { Value = a.Id.ToString(), Text = a.Name })
                .ToList();

            return View(incomes);
        }

        [HttpGet]
        public IActionResult CheckDuplicate(int categoryId, decimal amount, DateTime? date, int? accountId, string? description, int? excludeId)
        {
            if (!date.HasValue || categoryId <= 0 || amount <= 0 || !accountId.HasValue)
                return Json(new { duplicate = false });
            var day = date.Value.Date;
            var nextDay = day.AddDays(1);
            var normalizedDescription = description?.Trim() ?? string.Empty;
            var duplicate = _context.Incomes.Any(income => income.UserId == UserId
                && income.IncomeCategoryId == categoryId && income.AccountId == accountId
                && income.Amount == amount && income.IncomeDate >= day && income.IncomeDate < nextDay
                && (income.Description ?? string.Empty) == normalizedDescription
                && (!excludeId.HasValue || income.Id != excludeId.Value));
            return Json(new { duplicate, message = "A matching income with the same date, category, account, amount, and description already exists." });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Create(Income income)
        {
            var category = _context.IncomeCategories.FirstOrDefault(c => c.Id == income.IncomeCategoryId && c.UserId == UserId && c.IsActive
                && c.Name != "Cash" && c.Name != "To Cash");
            var account = income.AccountId.HasValue
                ? _context.Accounts.FirstOrDefault(a => a.Id == income.AccountId.Value && a.UserId == UserId && a.IsActive)
                : null;
            if (income.Amount <= 0) ModelState.AddModelError(nameof(income.Amount), "Amount must be greater than zero.");
            if (income.IncomeDate == default) ModelState.AddModelError(nameof(income.IncomeDate), "Select an income date.");
            else if (income.IncomeDate.Date > DateTime.Today) ModelState.AddModelError(nameof(income.IncomeDate), "Income date cannot be in the future.");
            if (category == null) ModelState.AddModelError(nameof(income.IncomeCategoryId), "Select an active income category.");
            if (account == null) ModelState.AddModelError(nameof(income.AccountId), "Select an active account that belongs to you.");

            if (ModelState.IsValid)
            {
                using var transaction = _context.Database.BeginTransaction();
                try
                {
                    income.Id = 0;
                    income.UserId = UserId;
                    income.CreatedOn = DateTime.Now;
                    _context.Incomes.Add(income);

                    _balances.Adjust(UserId!, account!.Id, income.Amount, requireActive: true);

                    _context.SaveChanges();
                    transaction.Commit();
                    TempData["SuccessMessage"] = "Income record added successfully!";

                    if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                        return Json(new { success = true, redirectUrl = Url.Action(nameof(Index)) });
                    return RedirectToAction(nameof(Index));
                }
                catch
                {
                    transaction.Rollback();
                    if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                        return Json(new { success = false, errors = new[] { "Failed to add income record." } });
                    TempData["ErrorMessage"] = "Failed to add income record.";
                    ModelState.AddModelError("", "Error saving income record.");
                }
            }

            if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            {
                var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage);
                return Json(new { success = false, errors });
            }

            ViewBag.IncomeCategoryList = new SelectList(_context.IncomeCategories.Where(c => c.IsActive && c.UserId == UserId), "Id", "Name", income.IncomeCategoryId);
            ViewBag.AccountList = new SelectList(_context.Accounts.Where(a => a.IsActive && a.UserId == UserId), "Id", "Name", income.AccountId);
            return View(income);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Edit(Income income)
        {
            var existingIncome = _context.Incomes.FirstOrDefault(i => i.Id == income.Id && i.UserId == UserId);
            if (existingIncome == null) return NotFound();

            var category = _context.IncomeCategories.FirstOrDefault(c => c.Id == income.IncomeCategoryId && c.UserId == UserId && c.IsActive
                && c.Name != "Cash" && c.Name != "To Cash");
            var account = income.AccountId.HasValue
                ? _context.Accounts.FirstOrDefault(a => a.Id == income.AccountId.Value && a.UserId == UserId && a.IsActive)
                : null;
            if (income.Amount <= 0) ModelState.AddModelError(nameof(income.Amount), "Amount must be greater than zero.");
            if (income.IncomeDate == default) ModelState.AddModelError(nameof(income.IncomeDate), "Select an income date.");
            else if (income.IncomeDate.Date > DateTime.Today) ModelState.AddModelError(nameof(income.IncomeDate), "Income date cannot be in the future.");
            if (category == null) ModelState.AddModelError(nameof(income.IncomeCategoryId), "Select an active income category.");
            if (account == null) ModelState.AddModelError(nameof(income.AccountId), "Select an active account that belongs to you.");

            if (ModelState.IsValid)
            {
                using var transaction = _context.Database.BeginTransaction();
                try
                {
                    var oldAccountId = existingIncome.AccountId;
                    var oldAmount = existingIncome.Amount;

                    if (oldAccountId.HasValue)
                        _balances.Adjust(UserId!, oldAccountId, -oldAmount);

                    _balances.Adjust(UserId!, account!.Id, income.Amount, requireActive: true);

                    existingIncome.IncomeCategoryId = income.IncomeCategoryId;
                    existingIncome.Amount = income.Amount;
                    existingIncome.IncomeDate = income.IncomeDate;
                    existingIncome.Description = income.Description;
                    existingIncome.AccountId = income.AccountId;
                    _context.SaveChanges();
                    transaction.Commit();
                    TempData["SuccessMessage"] = "Income record updated successfully!";

                    if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                        return Json(new { success = true, redirectUrl = Url.Action(nameof(Index)) });
                    return RedirectToAction(nameof(Index));
                }
                catch
                {
                    transaction.Rollback();
                    if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                        return Json(new { success = false, errors = new[] { "Failed to update income record." } });
                    TempData["ErrorMessage"] = "Failed to update income record.";
                    ModelState.AddModelError("", "Error updating income record.");
                }
            }

            if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            {
                var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage);
                return Json(new { success = false, errors });
            }

            ViewBag.IncomeCategoryList = new SelectList(_context.IncomeCategories.Where(c => c.IsActive && c.UserId == UserId), "Id", "Name", income.IncomeCategoryId);
            ViewBag.AccountList = new SelectList(_context.Accounts.Where(a => a.IsActive && a.UserId == UserId), "Id", "Name", income.AccountId);
            return View(income);
        }

        public IActionResult Delete(int id)
        {
            var income = _context.Incomes.FirstOrDefault(i => i.Id == id && i.UserId == UserId);
            if (income == null) return NotFound();

            using var transaction = _context.Database.BeginTransaction();
            try
            {
                if (income.AccountId.HasValue)
                    _balances.Adjust(UserId!, income.AccountId, -income.Amount);

                _context.Incomes.Remove(income);
                _context.SaveChanges();
                transaction.Commit();
                TempData["DeleteMessage"] = "Income record deleted successfully!";
            }
            catch
            {
                transaction.Rollback();
                TempData["ErrorMessage"] = "Failed to delete income record.";
            }

            return RedirectToAction(nameof(Index));
        }
    }
}
