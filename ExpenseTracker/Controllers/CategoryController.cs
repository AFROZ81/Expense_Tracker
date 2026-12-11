using System.Linq;
using ExpenseTracker.Data;
using ExpenseTracker.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ExpenseTracker.Controllers
{
    [Authorize]
    public class CategoryController : BaseController
    {
        private readonly ApplicationDbContext _context;

        public CategoryController(ApplicationDbContext context)
        {
            _context = context;
        }

        // GET: Category
        public IActionResult Index()
        {
            var categories = _context.Categories.Where(c => c.UserId == UserId).ToList();
            return View(categories);
        }


        // POST: Category/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Create(Category category)
        {
            if (ModelState.IsValid)
            {
                category.Id = 0;
                category.UserId = UserId;
                category.CreatedOn = DateTime.UtcNow;
                _context.Categories.Add(category);
                _context.SaveChanges();
                TempData["SuccessMessage"] = "Category added successfully!";
                return RedirectToAction(nameof(Index));
            }

            return View(category);
        }

        // GET: Category/Edit/5

        // POST: Category/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Edit(Category category)
        {
            if (ModelState.IsValid)
            {
                var existing = _context.Categories.FirstOrDefault(c => c.Id == category.Id && c.UserId == UserId);
                if (existing == null) return NotFound();
                var isTransferCategory = string.Equals(existing.Name?.Trim(), "To Cash", StringComparison.OrdinalIgnoreCase);
                existing.Name = isTransferCategory ? "To Cash" : category.Name;
                existing.IsActive = isTransferCategory || category.IsActive;
                existing.Icon = category.Icon;
                existing.Color = category.Color;
                _context.SaveChanges();
                TempData["SuccessMessage"] = "Category updated successfully!";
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
            return View(category);
        }

        // GET: Category/Delete/5
        public IActionResult Delete(int id)
        {
            var category = _context.Categories.FirstOrDefault(c => c.Id == id && c.UserId == UserId);

            if (category == null)
            {
                return NotFound();
            }

            if (string.Equals(category.Name?.Trim(), "To Cash", StringComparison.OrdinalIgnoreCase))
            {
                TempData["ErrorMessage"] = "The To Cash transfer category is required and cannot be deleted.";
                return RedirectToAction(nameof(Index));
            }

            if (_context.Expenses.Any(expense => expense.CategoryId == category.Id && expense.UserId == UserId)
                || _context.Budgets.Any(budget => budget.CategoryId == category.Id && budget.UserId == UserId)
                || _context.RecurringTransactions.Any(rule => rule.UserId == UserId
                    && rule.Type == TransactionType.Expense && rule.CategoryId == category.Id))
            {
                TempData["ErrorMessage"] = "This category is used by existing expenses or budgets and cannot be deleted.";
                return RedirectToAction(nameof(Index));
            }

            try
            {
                _context.Categories.Remove(category);
                _context.SaveChanges();
                TempData["DeleteMessage"] = "Category deleted successfully!";
            }
            catch
            {
                TempData["ErrorMessage"] = "Failed to delete category.";
            }

            return RedirectToAction(nameof(Index));
        }
    }
}
