using ExpenseTracker.Data;
using ExpenseTracker.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace ExpenseTracker.Controllers
{
    [Authorize]
    public class IncomeController : BaseController
    {
        private readonly ApplicationDbContext _context;

        public IncomeController(ApplicationDbContext context)
        {
            _context = context;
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

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Create(Income income)
        {
            if (ModelState.IsValid)
            {
                using var transaction = _context.Database.BeginTransaction();
                try
                {
                    income.UserId = UserId;
                    _context.Incomes.Add(income);

                    var account = _context.Accounts.FirstOrDefault(a => a.Id == income.AccountId && a.UserId == UserId);
                    if (account != null)
                    {
                        account.CurrentBalance += income.Amount;
                        _context.Accounts.Update(account);
                    }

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
            if (ModelState.IsValid)
            {
                using var transaction = _context.Database.BeginTransaction();
                try
                {
                    var oldIncome = _context.Incomes.AsNoTracking().FirstOrDefault(i => i.Id == income.Id && i.UserId == UserId);
                    if (oldIncome == null) return NotFound();

                    var oldAccount = _context.Accounts.FirstOrDefault(a => a.Id == oldIncome.AccountId && a.UserId == UserId);
                    if (oldAccount != null)
                    {
                        oldAccount.CurrentBalance -= oldIncome.Amount;
                        _context.Accounts.Update(oldAccount);
                    }

                    var newAccount = _context.Accounts.FirstOrDefault(a => a.Id == income.AccountId && a.UserId == UserId);
                    if (newAccount != null)
                    {
                        newAccount.CurrentBalance += income.Amount;
                        _context.Accounts.Update(newAccount);
                    }

                    income.UserId = UserId;
                    _context.Incomes.Update(income);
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
                var account = _context.Accounts.FirstOrDefault(a => a.Id == income.AccountId && a.UserId == UserId);
                if (account != null)
                {
                    account.CurrentBalance -= income.Amount;
                    _context.Accounts.Update(account);
                }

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
