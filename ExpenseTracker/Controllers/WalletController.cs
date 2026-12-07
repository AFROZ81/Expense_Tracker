using ExpenseTracker.Data;
using ExpenseTracker.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Linq;

namespace ExpenseTracker.Controllers
{
    [Authorize]
    public class WalletController : BaseController
    {
        private readonly ApplicationDbContext _context;

        public WalletController(ApplicationDbContext context)
        {
            _context = context;
        }

        // GET: Account
        public IActionResult Index()
        {
            var accounts = _context.Accounts.Where(a => a.UserId == UserId).ToList();
            return View(accounts);
        }

        // POST: Account/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Create(Account account)
        {
            if (ModelState.IsValid)
            {
                account.UserId = UserId;
                account.CurrentBalance = account.InitialBalance;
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
                var existingAccount = _context.Accounts.AsNoTracking().FirstOrDefault(a => a.Id == account.Id && a.UserId == UserId);
                if (existingAccount == null) return NotFound();

                decimal balanceDiff = account.InitialBalance - existingAccount.InitialBalance;
                account.CurrentBalance = existingAccount.CurrentBalance + balanceDiff;
                account.UserId = UserId;

                _context.Accounts.Update(account);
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

            if ((account.Expenses?.Any() ?? false) || (account.Incomes?.Any() ?? false))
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
