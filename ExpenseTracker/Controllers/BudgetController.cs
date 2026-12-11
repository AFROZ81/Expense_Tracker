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
    public class BudgetController : BaseController
    {
        private readonly ApplicationDbContext _context;
        private readonly IBudgetCalculationService _calculations;

        public BudgetController(ApplicationDbContext context, IBudgetCalculationService calculations)
        {
            _context = context;
            _calculations = calculations;
        }

        // GET: Budget
        public IActionResult Index()
        {
            var now = DateTime.Now;
            var yearStart = new DateTime(now.Year, 1, 1);
            var nextYearStart = yearStart.AddYears(1);
            var budgets = _context.Budgets
                .Include(b => b.Category)
                .Where(b => b.PeriodStart < nextYearStart && b.PeriodEnd >= yearStart && b.UserId == UserId)
                .OrderByDescending(b => b.PeriodStart)
                .ToList();

            foreach (var budget in budgets)
            {
                var actual = _calculations.GetActualSpending(budget, UserId!);
                var carryover = _calculations.GetCarryover(budget, UserId!);
                ViewData[$"Actual_{budget.Id}"] = actual;
                ViewData[$"Carryover_{budget.Id}"] = carryover;
                ViewData[$"Effective_{budget.Id}"] = budget.Amount + carryover;
            }

            ViewBag.CategoryList = new SelectList(_context.Categories.Where(c => c.IsActive && c.UserId == UserId && c.Name != "To Cash"), "Id", "Name");
            return View(budgets);
        }

        // GET: Budget/Create
        public IActionResult Create()
        {
            return RedirectToAction(nameof(Index));
        }

        // POST: Budget/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Create(Budget budget)
        {
            ValidateBudgetCategory(budget.CategoryId);
            ValidateBudgetPeriod(budget);
            if (ModelState.IsValid)
            {
                if (HasOverlappingBudget(budget, null))
                {
                    ModelState.AddModelError(string.Empty, "This category already has a budget that overlaps these dates.");
                }
                else
                {
                    budget.Id = 0;
                    budget.CreatedOn = DateTime.Now;
                    budget.UserId = UserId;
                    SetLegacyPeriodFields(budget);
                    _context.Budgets.Add(budget);
                    _context.SaveChanges();
                    TempData["SuccessMessage"] = "Budget created successfully!";
                    if (Request.Headers["X-Requested-With"] == "XMLHttpRequest") return Json(new { success = true });
                    return RedirectToAction(nameof(Index));
                }
            }

            if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                return BadRequest(new { success = false, errors = ModelState.Values.SelectMany(value => value.Errors).Select(error => error.ErrorMessage) });
            ViewBag.CategoryList = new SelectList(_context.Categories.Where(c => c.IsActive && c.UserId == UserId && c.Name != "To Cash"), "Id", "Name", budget.CategoryId);
            return View(budget);
        }

        // GET: Budget/Edit/5
        public IActionResult Edit(int id)
        {
            return RedirectToAction(nameof(Index));
        }

        // POST: Budget/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Edit(Budget budget)
        {
            var existing = _context.Budgets.FirstOrDefault(b => b.Id == budget.Id && b.UserId == UserId);
            if (existing == null) return NotFound();
            ValidateBudgetCategory(budget.CategoryId);
            ValidateBudgetPeriod(budget);
            if (ModelState.IsValid)
            {
                if (HasOverlappingBudget(budget, budget.Id))
                    ModelState.AddModelError(string.Empty, "This category already has a budget that overlaps these dates.");
                else
                {
                    existing.CategoryId = budget.CategoryId;
                    existing.Amount = budget.Amount;
                    existing.PeriodType = budget.PeriodType;
                    existing.PeriodStart = budget.PeriodStart.Date;
                    existing.PeriodEnd = budget.PeriodEnd.Date;
                    existing.RolloverEnabled = budget.RolloverEnabled;
                    existing.AlertThresholdPercent = budget.AlertThresholdPercent;
                    SetLegacyPeriodFields(existing);
                    _context.SaveChanges();
                    TempData["SuccessMessage"] = "Budget updated successfully!";
                    if (Request.Headers["X-Requested-With"] == "XMLHttpRequest") return Json(new { success = true });
                    return RedirectToAction(nameof(Index));
                }
            }

            if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                return BadRequest(new { success = false, errors = ModelState.Values.SelectMany(value => value.Errors).Select(error => error.ErrorMessage) });
            ViewBag.CategoryList = new SelectList(_context.Categories.Where(c => c.IsActive && c.UserId == UserId && c.Name != "To Cash"), "Id", "Name", budget.CategoryId);
            return View(budget);
        }

        // GET: Budget/Delete/5
        public IActionResult Delete(int id)
        {
            var budget = _context.Budgets.FirstOrDefault(b => b.Id == id && b.UserId == UserId);
            if (budget != null)
            {
                try
                {
                    _context.Budgets.Remove(budget);
                    _context.SaveChanges();
                    TempData["DeleteMessage"] = "Budget deleted successfully!";
                }
                catch
                {
                    TempData["ErrorMessage"] = "Failed to delete budget.";
                }
            }
            return RedirectToAction(nameof(Index));
        }

        private void ValidateBudgetCategory(int categoryId)
        {
            if (!_context.Categories.Any(c => c.Id == categoryId && c.UserId == UserId && c.IsActive && c.Name != "To Cash"))
                ModelState.AddModelError(nameof(Budget.CategoryId), "Select an active expense category that belongs to you.");
        }

        private void ValidateBudgetPeriod(Budget budget)
        {
            if (!Enum.IsDefined(budget.PeriodType))
                ModelState.AddModelError(nameof(Budget.PeriodType), "Select a valid budget period.");
            if (budget.PeriodStart == default || budget.PeriodEnd == default)
            {
                ModelState.AddModelError(nameof(Budget.PeriodStart), "Choose the period start and end dates.");
                return;
            }

            var start = budget.PeriodStart.Date;
            var end = budget.PeriodEnd.Date;
            if (start.Year < 2000 || end.Year > 9999 || end < start)
            {
                ModelState.AddModelError(nameof(Budget.PeriodEnd), "Choose a valid period range.");
                return;
            }

            var expectedEnd = budget.PeriodType switch
            {
                BudgetPeriodType.Monthly when start.Day == 1 => start.AddMonths(1).AddDays(-1),
                BudgetPeriodType.Quarterly when start.Day == 1 && (start.Month - 1) % 3 == 0 => start.AddMonths(3).AddDays(-1),
                BudgetPeriodType.Yearly when start.Month == 1 && start.Day == 1 => start.AddYears(1).AddDays(-1),
                _ => (DateTime?)null
            };
            if (budget.PeriodType != BudgetPeriodType.Custom && (!expectedEnd.HasValue || end != expectedEnd.Value))
                ModelState.AddModelError(nameof(Budget.PeriodEnd), "The dates do not match the selected monthly, quarterly, or yearly period.");
            if (budget.AlertThresholdPercent is < 1 or > 100)
                ModelState.AddModelError(nameof(Budget.AlertThresholdPercent), "Alert threshold must be between 1 and 100 percent.");

            budget.PeriodStart = start;
            budget.PeriodEnd = end;
            SetLegacyPeriodFields(budget);
        }

        private bool HasOverlappingBudget(Budget budget, int? excludeId) => _context.Budgets.Any(existing => existing.UserId == UserId
            && existing.CategoryId == budget.CategoryId
            && (!excludeId.HasValue || existing.Id != excludeId.Value)
            && existing.PeriodStart <= budget.PeriodEnd.Date && existing.PeriodEnd >= budget.PeriodStart.Date);

        private static void SetLegacyPeriodFields(Budget budget)
        {
            budget.Month = budget.PeriodStart.Month;
            budget.Year = budget.PeriodStart.Year;
        }
    }
}
