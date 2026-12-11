using ExpenseTracker.Data;
using ExpenseTracker.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ExpenseTracker.Controllers
{
    [Authorize]
    public class IncomeCategoryController : BaseController
    {
        private readonly ApplicationDbContext _context;

        public IncomeCategoryController(ApplicationDbContext context)
        {
            _context = context;
        }

        public IActionResult Index()
        {
            var categories = _context.IncomeCategories.Where(c => c.UserId == UserId).ToList();
            return View(categories);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Create(IncomeCategory category)
        {
            if (ModelState.IsValid)
            {
                category.Id = 0;
                category.UserId = UserId;
                _context.IncomeCategories.Add(category);
                _context.SaveChanges();
                TempData["SuccessMessage"] = "Income category added successfully!";
                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                    return Json(new { success = true, redirectUrl = Url.Action(nameof(Index)) });
                return RedirectToAction(nameof(Index));
            }

            if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            {
                var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage);
                return Json(new { success = false, errors });
            }
            return View(category);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Edit(IncomeCategory category)
        {
            if (ModelState.IsValid)
            {
                var existing = _context.IncomeCategories.FirstOrDefault(c => c.Id == category.Id && c.UserId == UserId);
                if (existing == null) return NotFound();
                existing.Name = category.Name;
                existing.IsActive = category.IsActive;
                _context.SaveChanges();
                TempData["SuccessMessage"] = "Income category updated successfully!";
                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                    return Json(new { success = true, redirectUrl = Url.Action(nameof(Index)) });
                return RedirectToAction(nameof(Index));
            }

            if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            {
                var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage);
                return Json(new { success = false, errors });
            }
            return View(category);
        }

        public IActionResult Delete(int id)
        {
            var category = _context.IncomeCategories.FirstOrDefault(c => c.Id == id && c.UserId == UserId);
            if (category == null) return NotFound();

            if (_context.Incomes.Any(income => income.IncomeCategoryId == category.Id && income.UserId == UserId)
                || _context.RecurringTransactions.Any(rule => rule.UserId == UserId
                    && rule.Type == TransactionType.Income && rule.CategoryId == category.Id))
            {
                TempData["ErrorMessage"] = "This income category is used by existing income or recurring rules and cannot be deleted.";
                return RedirectToAction(nameof(Index));
            }

            try
            {
                _context.IncomeCategories.Remove(category);
                _context.SaveChanges();
                TempData["DeleteMessage"] = "Income category deleted successfully!";
            }
            catch
            {
                TempData["ErrorMessage"] = "Failed to delete income category.";
            }
            return RedirectToAction(nameof(Index));
        }
    }
}
