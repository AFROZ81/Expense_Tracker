using ExpenseTracker.Data;
using ExpenseTracker.Models.Entities;
using ExpenseTracker.Models.ViewModels;
using ExpenseTracker.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ExpenseTracker.Controllers;

[Authorize]
public class PlanningController : BaseController
{
    private readonly ApplicationDbContext _db;
    private readonly IAccountBalanceService _balances;
    public PlanningController(ApplicationDbContext db, IAccountBalanceService balances) { _db = db; _balances = balances; }

    public async Task<IActionResult> Index(string? tab)
    {
        tab = NormalizeTab(tab, "goals");
        ViewData["ActivePlanningTab"] = tab;
        var uid = UserId!;
        var goals = await _db.SavingsGoals.Include(g => g.Contributions).Where(g => g.UserId == uid).OrderBy(g => g.IsCompleted).ThenBy(g => g.TargetDate).ToListAsync();
        var obligations = await _db.TrackedObligations.Include(o => o.OpeningAccount).Include(o => o.Payments).ThenInclude(p => p.Account).Where(o => o.UserId == uid).OrderBy(o => o.DueDate).ToListAsync();
        var subscriptions = await _db.Subscriptions.Include(s => s.Account).Where(s => s.UserId == uid).OrderBy(s => s.NextDueDate).ToListAsync();
        return View(new PlanningViewModel
        {
            Goals = goals.Select(g => new GoalRow { Goal = g, Saved = g.Contributions.Sum(c => c.Amount), Contributions = g.Contributions.OrderByDescending(c => c.ContributionDate).ToList() }).ToList(),
            Obligations = obligations.Select(o => new ObligationRow { Obligation = o, Repaid = o.Payments.Sum(p => p.Amount), Payments = o.Payments.OrderByDescending(p => p.PaymentDate).ToList() }).ToList(),
            Subscriptions = subscriptions,
            Accounts = await _db.Accounts.Where(a => a.UserId == uid && a.IsActive).OrderBy(a => a.Name).ToListAsync()
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveGoal(SavingsGoal input, string? tab)
    {
        if (input.TargetAmount <= 0) ModelState.AddModelError(nameof(input.TargetAmount), "Target must be greater than zero.");
        if (input.TargetDate?.Date < DateTime.Today) ModelState.AddModelError(nameof(input.TargetDate), "Target date must be today or later.");
        SavingsGoal? goal = input.Id == 0 ? null : await _db.SavingsGoals.FirstOrDefaultAsync(g => g.Id == input.Id && g.UserId == UserId);
        if (input.Id != 0 && goal == null) return NotFound();
        if (goal != null)
        {
            var alreadySaved = await _db.SavingsGoalContributions.Where(c => c.SavingsGoalId == goal.Id).SumAsync(c => (decimal?)c.Amount) ?? 0;
            if (input.TargetAmount < alreadySaved) ModelState.AddModelError(nameof(input.TargetAmount), "The target cannot be lower than the amount already saved.");
        }
        if (!ModelState.IsValid) { TempData["PlanningError"] = ValidationSummary("Savings goal"); return RedirectToAction(nameof(Index), new { tab = NormalizeTab(tab, "goals") }); }
        if (goal == null) { goal = new SavingsGoal { UserId = UserId }; _db.SavingsGoals.Add(goal); }
        goal.Name = input.Name.Trim(); goal.TargetAmount = input.TargetAmount; goal.TargetDate = input.TargetDate?.Date; goal.Notes = input.Notes?.Trim();
        goal.IsCompleted = await _db.SavingsGoalContributions.Where(c => c.SavingsGoalId == goal.Id).SumAsync(c => (decimal?)c.Amount) >= input.TargetAmount;
        await _db.SaveChangesAsync(); return RedirectToAction(nameof(Index), new { tab = NormalizeTab(tab, "goals") });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddContribution(int goalId, decimal amount, DateTime date, string? note, string? tab)
    {
        var goal = await _db.SavingsGoals.Include(g => g.Contributions).FirstOrDefaultAsync(g => g.Id == goalId && g.UserId == UserId);
        if (goal == null) return NotFound();
        if (amount <= 0 || date.Date > DateTime.Today || goal.Contributions.Sum(c => c.Amount) + amount > goal.TargetAmount)
        { TempData["PlanningError"] = "Enter a positive contribution dated today or earlier, within the remaining goal amount."; return RedirectToAction(nameof(Index), new { tab = NormalizeTab(tab, "goals") }); }
        _db.SavingsGoalContributions.Add(new SavingsGoalContribution { SavingsGoalId = goal.Id, Amount = amount, ContributionDate = date.Date, Note = note?.Trim(), UserId = UserId });
        if (goal.Contributions.Sum(c => c.Amount) + amount >= goal.TargetAmount) goal.IsCompleted = true;
        await _db.SaveChangesAsync(); return RedirectToAction(nameof(Index), new { tab = NormalizeTab(tab, "goals") });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveObligation(TrackedObligation input, string? tab)
    {
        if (!Enum.IsDefined(input.Kind)) ModelState.AddModelError(nameof(input.Kind), "Choose debt or lent.");
        if (input.Principal <= 0) ModelState.AddModelError(nameof(input.Principal), "Amount must be greater than zero.");
        if (input.DueDate?.Date < DateTime.Today) ModelState.AddModelError(nameof(input.DueDate), "Due date must be today or later.");
        var openingAccount = await _db.Accounts.FirstOrDefaultAsync(a => a.Id == input.OpeningAccountId && a.UserId == UserId && a.IsActive);
        if (openingAccount == null) ModelState.AddModelError(nameof(input.OpeningAccountId), "Select one of your active accounts.");
        var item = input.Id == 0 ? null : await _db.TrackedObligations.FirstOrDefaultAsync(o => o.Id == input.Id && o.UserId == UserId);
        if (input.Id != 0 && item == null) return NotFound();
        if (item != null && input.Principal < (await _db.ObligationPayments.Where(p => p.TrackedObligationId == item.Id).SumAsync(p => (decimal?)p.Amount) ?? 0))
            ModelState.AddModelError(nameof(input.Principal), "The original amount cannot be lower than payments already recorded.");
        if (item != null && item.Kind != input.Kind && await _db.ObligationPayments.AnyAsync(p => p.TrackedObligationId == item.Id))
            ModelState.AddModelError(nameof(input.Kind), "The type cannot be changed after payments have been recorded.");
        if (!ModelState.IsValid) { TempData["PlanningError"] = ValidationSummary("Debt or lent entry"); return RedirectToAction(nameof(Index), new { tab = NormalizeTab(tab, "obligations") }); }
        await using var transaction = await _db.Database.BeginTransactionAsync();
        try
        {
            if (item == null) { item = new TrackedObligation { UserId = UserId }; _db.TrackedObligations.Add(item); }
            else if (item.OpeningAccountId.HasValue)
                _balances.Adjust(UserId!, item.OpeningAccountId, -OpeningDelta(item.Kind, item.Principal));

            item.Kind = input.Kind;
            item.Counterparty = input.Counterparty.Trim();
            item.Principal = input.Principal;
            item.OpeningAccountId = openingAccount!.Id;
            item.DueDate = input.DueDate?.Date;
            item.Notes = input.Notes?.Trim();
            _balances.Adjust(UserId!, openingAccount.Id, OpeningDelta(item.Kind, item.Principal), true);
            await _db.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
        return RedirectToAction(nameof(Index), new { tab = NormalizeTab(tab, "obligations") });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RecordPayment(int obligationId, decimal amount, DateTime date, int accountId, string? note, string? tab)
    {
        var item = await _db.TrackedObligations.Include(o => o.Payments).FirstOrDefaultAsync(o => o.Id == obligationId && o.UserId == UserId);
        if (item == null) return NotFound();
        var outstanding = item.Principal - item.Payments.Sum(p => p.Amount);
        var account = await _db.Accounts.FirstOrDefaultAsync(a => a.Id == accountId && a.UserId == UserId && a.IsActive);
        if (amount <= 0 || amount > outstanding || date.Date > DateTime.Today || account == null)
        { TempData["PlanningError"] = "Check the amount, date, and active account. Payment cannot exceed the outstanding balance."; return RedirectToAction(nameof(Index), new { tab = NormalizeTab(tab, "obligations") }); }
        _balances.Adjust(UserId!, accountId, item.Kind == ObligationKind.Debt ? -amount : amount, true);
        _db.ObligationPayments.Add(new ObligationPayment { TrackedObligationId = item.Id, Amount = amount, PaymentDate = date.Date, AccountId = accountId, Note = note?.Trim(), UserId = UserId });
        await _db.SaveChangesAsync(); return RedirectToAction(nameof(Index), new { tab = NormalizeTab(tab, "obligations") });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveSubscription(Subscription input, string? tab)
    {
        if (!Enum.IsDefined(input.Frequency)) ModelState.AddModelError(nameof(input.Frequency), "Choose a billing frequency.");
        if (input.Amount <= 0) ModelState.AddModelError(nameof(input.Amount), "Amount must be greater than zero.");
        if (input.NextDueDate.Date < DateTime.Today) ModelState.AddModelError(nameof(input.NextDueDate), "Next due date must be today or later.");
        if (input.AccountId.HasValue && !await _db.Accounts.AnyAsync(a => a.Id == input.AccountId && a.UserId == UserId && a.IsActive)) ModelState.AddModelError(nameof(input.AccountId), "Choose one of your active accounts.");
        var item = input.Id == 0 ? null : await _db.Subscriptions.FirstOrDefaultAsync(s => s.Id == input.Id && s.UserId == UserId);
        if (input.Id != 0 && item == null) return NotFound();
        if (!ModelState.IsValid) { TempData["PlanningError"] = ValidationSummary("Subscription"); return RedirectToAction(nameof(Index), new { tab = NormalizeTab(tab, "subscriptions") }); }
        if (item == null) { item = new Subscription { UserId = UserId }; _db.Subscriptions.Add(item); }
        item.Name = input.Name.Trim(); item.Amount = input.Amount; item.Frequency = input.Frequency; item.NextDueDate = input.NextDueDate.Date; item.ReminderDays = input.ReminderDays; item.AccountId = input.AccountId; item.Notes = input.Notes?.Trim();
        await _db.SaveChangesAsync(); return RedirectToAction(nameof(Index), new { tab = NormalizeTab(tab, "subscriptions") });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RenewSubscription(int id, string? tab)
    {
        var item = await _db.Subscriptions.FirstOrDefaultAsync(s => s.Id == id && s.UserId == UserId);
        if (item == null) return NotFound();
        item.NextDueDate = item.Frequency switch { BillingFrequency.Weekly => item.NextDueDate.AddDays(7), BillingFrequency.Monthly => item.NextDueDate.AddMonths(1), BillingFrequency.Quarterly => item.NextDueDate.AddMonths(3), _ => item.NextDueDate.AddYears(1) };
        await _db.SaveChangesAsync(); return RedirectToAction(nameof(Index), new { tab = NormalizeTab(tab, "subscriptions") });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleSubscription(int id, string? tab)
    {
        var item = await _db.Subscriptions.FirstOrDefaultAsync(s => s.Id == id && s.UserId == UserId);
        if (item == null) return NotFound(); item.IsActive = !item.IsActive; await _db.SaveChangesAsync(); return RedirectToAction(nameof(Index), new { tab = NormalizeTab(tab, "subscriptions") });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteGoal(int id, string? tab)
    {
        var goal = await _db.SavingsGoals.FirstOrDefaultAsync(item => item.Id == id && item.UserId == UserId);
        if (goal == null) return NotFound();

        _db.SavingsGoals.Remove(goal);
        await _db.SaveChangesAsync();
        return RedirectToAction(nameof(Index), new { tab = NormalizeTab(tab, "goals") });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteObligation(int id, string? tab)
    {
        var item = await _db.TrackedObligations
            .Include(obligation => obligation.Payments)
            .FirstOrDefaultAsync(obligation => obligation.Id == id && obligation.UserId == UserId);
        if (item == null) return NotFound();

        await using var transaction = await _db.Database.BeginTransactionAsync();
        try
        {
            if (item.OpeningAccountId.HasValue)
                _balances.Adjust(UserId!, item.OpeningAccountId, -OpeningDelta(item.Kind, item.Principal));

            foreach (var payment in item.Payments)
            {
                var reversePayment = item.Kind == ObligationKind.Debt ? payment.Amount : -payment.Amount;
                _balances.Adjust(UserId!, payment.AccountId, reversePayment);
            }

            _db.TrackedObligations.Remove(item);
            await _db.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }

        return RedirectToAction(nameof(Index), new { tab = NormalizeTab(tab, "obligations") });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteSubscription(int id, string? tab)
    {
        var subscription = await _db.Subscriptions.FirstOrDefaultAsync(item => item.Id == id && item.UserId == UserId);
        if (subscription == null) return NotFound();

        _db.Subscriptions.Remove(subscription);
        await _db.SaveChangesAsync();
        return RedirectToAction(nameof(Index), new { tab = NormalizeTab(tab, "subscriptions") });
    }

    private static string NormalizeTab(string? tab, string fallback) => tab is "goals" or "obligations" or "subscriptions" ? tab : fallback;
    private static decimal OpeningDelta(ObligationKind kind, decimal principal) => kind == ObligationKind.Debt ? principal : -principal;

    private string ValidationSummary(string context)
    {
        var errors = ModelState
            .Where(entry => entry.Value is { ValidationState: Microsoft.AspNetCore.Mvc.ModelBinding.ModelValidationState.Invalid })
            .SelectMany(entry => entry.Value!.Errors.Select(error =>
                string.IsNullOrWhiteSpace(error.ErrorMessage)
                    ? $"{entry.Key}: {error.Exception?.GetBaseException().Message ?? "Invalid value."}"
                    : $"{entry.Key}: {error.ErrorMessage}"))
            .Distinct()
            .ToArray();
        return errors.Length == 0 ? $"{context}: please check the entered values." : $"{context}: " + string.Join(" · ", errors);
    }
}
