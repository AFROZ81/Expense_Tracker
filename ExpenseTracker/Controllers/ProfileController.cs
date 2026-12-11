using ExpenseTracker.Data;
using ExpenseTracker.Models.Entities;
using ExpenseTracker.Models.ViewModels;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ExpenseTracker.Controllers
{
    [Authorize]
    public class ProfileController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly SignInManager<ApplicationUser> _signInManager;

        public ProfileController(ApplicationDbContext context, UserManager<ApplicationUser> userManager, SignInManager<ApplicationUser> signInManager)
        {
            _context = context;
            _userManager = userManager;
            _signInManager = signInManager;
        }

        public async Task<IActionResult> Index()
        {
            var userId = _userManager.GetUserId(User);
            if (string.IsNullOrWhiteSpace(userId))
            {
                return RedirectToAction("Login", "Account");
            }

            var user = await _userManager.Users.FirstOrDefaultAsync(u => u.Id == userId);
            if (user == null)
            {
                return NotFound();
            }

            var vm = new ProfileViewModel
            {
                FullName = user.FullName ?? user.UserName ?? "User",
                Email = user.Email ?? string.Empty,
                CreatedOn = user.CreatedOn,
                AccountCount = _context.Accounts.Count(a => a.UserId == userId),
                CategoryCount = _context.Categories.Count(c => c.UserId == userId),
                ExpenseCount = _context.Expenses.Count(e => e.UserId == userId),
                IncomeCount = _context.Incomes.Count(i => i.UserId == userId),
                BudgetCount = _context.Budgets.Count(b => b.UserId == userId),
                AutomationCount = _context.RecurringTransactions.Count(r => r.UserId == userId),
                TotalBalance = _context.Accounts.Where(a => a.UserId == userId).Sum(a => (decimal?)a.CurrentBalance) ?? 0,
                TotalIncome = _context.Incomes.Where(i => i.UserId == userId).Sum(i => (decimal?)i.Amount) ?? 0,
                TotalExpense = _context.Expenses
                    .Include(e => e.Category)
                    .Where(e => e.UserId == userId && e.Category.Name != "To Cash")
                    .Sum(e => (decimal?)e.Amount) ?? 0,
                RecentAccounts = _context.Accounts
                    .Where(a => a.UserId == userId)
                    .OrderByDescending(a => a.CreatedOn)
                    .Take(3)
                    .ToList()
            };

            return View(vm);
        }

        [HttpGet]
        public async Task<IActionResult> ExportData()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return NotFound();
            var userId = user.Id;

            var export = new
            {
                ExportedAtUtc = DateTime.UtcNow,
                Profile = new { user.FullName, user.Email, user.CreatedOn },
                Accounts = await _context.Accounts.Where(item => item.UserId == userId)
                    .Select(item => new { item.Id, item.Name, item.Type, item.InitialBalance, item.CurrentBalance, item.IsActive, item.CreatedOn })
                    .ToListAsync(),
                ExpenseCategories = await _context.Categories.Where(item => item.UserId == userId)
                    .Select(item => new { item.Id, item.Name, item.IsActive, item.Icon, item.Color, item.CreatedOn })
                    .ToListAsync(),
                IncomeCategories = await _context.IncomeCategories.Where(item => item.UserId == userId)
                    .Select(item => new { item.Id, item.Name, item.IsActive })
                    .ToListAsync(),
                Expenses = await _context.Expenses.Where(item => item.UserId == userId)
                    .Select(item => new { item.Id, item.CategoryId, Category = item.Category.Name, item.Amount, item.ExpenseDate, item.Description, item.AccountId, Account = item.Account == null ? null : item.Account.Name, item.CreatedOn, item.ImportBatchId })
                    .ToListAsync(),
                Incomes = await _context.Incomes.Where(item => item.UserId == userId)
                    .Select(item => new { item.Id, item.IncomeCategoryId, Category = item.IncomeCategory == null ? null : item.IncomeCategory.Name, item.Amount, item.IncomeDate, item.Description, item.AccountId, Account = item.Account == null ? null : item.Account.Name, item.CreatedOn, item.ImportBatchId })
                    .ToListAsync(),
                Budgets = await _context.Budgets.Where(item => item.UserId == userId)
                    .Select(item => new { item.Id, item.CategoryId, Category = item.Category.Name, item.Amount, item.PeriodType, item.PeriodStart, item.PeriodEnd, item.RolloverEnabled, item.AlertThresholdPercent })
                    .ToListAsync(),
                AccountReconciliations = await _context.AccountReconciliations.Where(item => item.UserId == userId)
                    .Select(item => new { item.Id, item.AccountId, item.CalculatedBalance, item.ActualBalance, item.Adjustment, item.Reason, item.CreatedOn })
                    .ToListAsync(),
                ImportBatches = await _context.TransactionImportBatches.Where(item => item.UserId == userId)
                    .Select(item => new { item.Id, item.Type, item.ImportedCount, item.CreatedOn, item.UndoneOn })
                    .ToListAsync(),
                RecurringTransactions = await _context.RecurringTransactions.Where(item => item.UserId == userId)
                    .Select(item => new { item.Id, item.Description, item.Amount, item.Frequency, item.Type, item.StartDate, item.LastProcessedDate, item.EndDate, item.IsActive, item.CategoryId, item.AccountId })
                    .ToListAsync(),
                RecurringOccurrences = await _context.RecurringTransactionOccurrences.Where(item => item.UserId == userId)
                    .Select(item => new { item.Id, item.RecurringTransactionId, item.ScheduledDate, item.CreatedOn })
                    .ToListAsync(),
                SavingsGoals = await _context.SavingsGoals.Where(item => item.UserId == userId)
                    .Select(item => new
                    {
                        Goal = new { item.Id, item.Name, item.TargetAmount, item.TargetDate, item.Notes, item.IsCompleted, item.CreatedOn },
                        Contributions = item.Contributions.Select(contribution => new
                        {
                            contribution.Id, contribution.Amount, contribution.ContributionDate, contribution.Note, contribution.CreatedOn
                        }).ToList()
                    }).ToListAsync(),
                DebtAndLent = await _context.TrackedObligations.Where(item => item.UserId == userId)
                    .Select(item => new
                    {
                        Obligation = new { item.Id, item.Kind, item.Counterparty, item.Principal, item.OpeningAccountId, item.DueDate, item.Notes, item.CreatedOn },
                        Payments = item.Payments.Select(payment => new
                        {
                            payment.Id, payment.Amount, payment.PaymentDate, payment.AccountId, payment.Note, payment.CreatedOn
                        }).ToList()
                    }).ToListAsync(),
                Subscriptions = await _context.Subscriptions.Where(item => item.UserId == userId)
                    .Select(item => new { item.Id, item.Name, item.Amount, item.Frequency, item.NextDueDate, item.ReminderDays, item.AccountId, item.IsActive, item.Notes, item.CreatedOn })
                    .ToListAsync(),
                ExpectedCashFlows = await _context.ExpectedCashFlows.Where(item => item.UserId == userId)
                    .Select(item => new { item.Id, item.Type, item.Description, item.Amount, item.ExpectedDate, item.AccountId, item.CreatedOn })
                    .ToListAsync()
            };

            var bytes = JsonSerializer.SerializeToUtf8Bytes(export, new JsonSerializerOptions { WriteIndented = true });
            return File(bytes, "application/json", $"ExpenseTracker_Data_{DateTime.Today:yyyyMMdd}.json");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteAccount(DeleteAccountViewModel model)
        {
            if (!ModelState.IsValid) return RedirectToAction(nameof(Index));

            var user = await _userManager.GetUserAsync(User);
            if (user == null) return NotFound();
            if (!string.Equals(user.Email, model.EmailConfirmation.Trim(), StringComparison.OrdinalIgnoreCase)
                || !await _userManager.CheckPasswordAsync(user, model.Password))
            {
                TempData["ErrorMessage"] = "The email or password did not match. Your account was not deleted.";
                return RedirectToAction(nameof(Index));
            }

            await using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                var userId = user.Id;
                await _context.Expenses.Where(item => item.UserId == userId).ExecuteDeleteAsync();
                await _context.Incomes.Where(item => item.UserId == userId).ExecuteDeleteAsync();
                await _context.TransactionImportBatches.Where(item => item.UserId == userId).ExecuteDeleteAsync();
                await _context.ObligationPayments.Where(item => item.UserId == userId).ExecuteDeleteAsync();
                await _context.TrackedObligations.Where(item => item.UserId == userId).ExecuteDeleteAsync();
                await _context.SavingsGoalContributions.Where(item => item.UserId == userId).ExecuteDeleteAsync();
                await _context.SavingsGoals.Where(item => item.UserId == userId).ExecuteDeleteAsync();
                await _context.RecurringTransactionOccurrences.Where(item => item.UserId == userId).ExecuteDeleteAsync();
                await _context.RecurringTransactions.Where(item => item.UserId == userId).ExecuteDeleteAsync();
                await _context.Subscriptions.Where(item => item.UserId == userId).ExecuteDeleteAsync();
                await _context.ExpectedCashFlows.Where(item => item.UserId == userId).ExecuteDeleteAsync();
                await _context.AccountReconciliations.Where(item => item.UserId == userId).ExecuteDeleteAsync();
                await _context.Budgets.Where(item => item.UserId == userId).ExecuteDeleteAsync();
                await _context.Categories.Where(item => item.UserId == userId).ExecuteDeleteAsync();
                await _context.IncomeCategories.Where(item => item.UserId == userId).ExecuteDeleteAsync();
                await _context.Accounts.Where(item => item.UserId == userId).ExecuteDeleteAsync();

                var deleteResult = await _userManager.DeleteAsync(user);
                if (!deleteResult.Succeeded)
                    throw new InvalidOperationException("Identity could not complete the account deletion.");

                await transaction.CommitAsync();
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }

            await _signInManager.SignOutAsync();
            return RedirectToAction("Index", "Home");
        }

        // GET: Change Password
        [HttpGet]
        public async Task<IActionResult> ChangePassword()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return NotFound();
            var model = new ChangePasswordViewModel();
            return View(model);
        }

        // POST: Change Password
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ChangePassword(ChangePasswordViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return NotFound();

            var result = await _userManager.ChangePasswordAsync(user, model.CurrentPassword, model.NewPassword);
            if (result.Succeeded)
            {
                await _signInManager.RefreshSignInAsync(user);
                TempData["SuccessMessage"] = "Password changed successfully.";
                return RedirectToAction(nameof(Index));
            }
            foreach (var error in result.Errors)
                ModelState.AddModelError(string.Empty, error.Description);
            return View(model);
        }

        [HttpGet]
        public async Task<IActionResult> Edit()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return NotFound();
            }

            var model = new EditProfileViewModel
            {
                FullName = user.FullName ?? user.UserName ?? string.Empty,
                Email = user.Email ?? string.Empty
            };

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(EditProfileViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return NotFound();
            }

            // Check email uniqueness if changed
            if (user.Email != model.Email)
            {
                var existingUser = await _userManager.FindByEmailAsync(model.Email);
                if (existingUser != null && existingUser.Id != user.Id)
                {
                    ModelState.AddModelError("Email", "Email is already in use by another account.");
                    return View(model);
                }

                var setEmailResult = await _userManager.SetEmailAsync(user, model.Email);
                if (!setEmailResult.Succeeded)
                {
                    foreach (var error in setEmailResult.Errors)
                        ModelState.AddModelError(string.Empty, error.Description);
                    return View(model);
                }
                
                var setUserNameResult = await _userManager.SetUserNameAsync(user, model.Email);
                if (!setUserNameResult.Succeeded)
                {
                    foreach (var error in setUserNameResult.Errors)
                        ModelState.AddModelError(string.Empty, error.Description);
                    return View(model);
                }
            }

            // Update FullName
            if (user.FullName != model.FullName)
            {
                user.FullName = model.FullName;
                var updateResult = await _userManager.UpdateAsync(user);
                if (!updateResult.Succeeded)
                {
                    foreach (var error in updateResult.Errors)
                        ModelState.AddModelError(string.Empty, error.Description);
                    return View(model);
                }
            }

            TempData["SuccessMessage"] = "Profile updated successfully.";
            return RedirectToAction(nameof(Index));
        }
    }
}
