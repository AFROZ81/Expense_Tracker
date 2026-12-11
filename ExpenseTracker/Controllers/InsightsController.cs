using ExpenseTracker.Data;
using ExpenseTracker.Models.Entities;
using ExpenseTracker.Models.ViewModels;
using ExpenseTracker.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ExpenseTracker.Controllers;

[Authorize]
public class InsightsController : BaseController
{
    private readonly ApplicationDbContext _db;
    private readonly IBudgetCalculationService _budgets;

    public InsightsController(ApplicationDbContext db, IBudgetCalculationService budgets)
    {
        _db = db;
        _budgets = budgets;
    }

    public async Task<IActionResult> Index()
    {
        var userId = UserId!;
        var today = DateTime.Today;
        var monthStart = new DateTime(today.Year, today.Month, 1);
        var priorMonthStart = monthStart.AddMonths(-1);
        var yearAgoStart = monthStart.AddYears(-1);
        var monthProgressEnd = today.AddDays(1);
        var lastTwelveStart = monthStart.AddMonths(-12);
        var anomalyStart = today.AddDays(-90);

        var previousMonthEnd = priorMonthStart.AddDays(Math.Min(today.Day, DateTime.DaysInMonth(priorMonthStart.Year, priorMonthStart.Month)));
        var yearAgoEnd = yearAgoStart.AddDays(Math.Min(today.Day, DateTime.DaysInMonth(yearAgoStart.Year, yearAgoStart.Month)));
        var expenseDaily = await _db.Expenses
            .Where(expense => expense.UserId == userId
                && expense.ExpenseDate >= lastTwelveStart
                && expense.ExpenseDate < monthProgressEnd
                && expense.Category.Name.ToLower() != "to cash")
            .GroupBy(expense => expense.ExpenseDate.Date)
            .Select(group => new { Date = group.Key, Total = group.Sum(expense => expense.Amount) })
            .ToListAsync();

        var incomeDaily = await _db.Incomes
            .Where(income => income.UserId == userId
                && income.IncomeDate >= lastTwelveStart
                && income.IncomeDate < monthProgressEnd)
            .GroupBy(income => income.IncomeDate.Date)
            .Select(group => new { Date = group.Key, Total = group.Sum(income => income.Amount) })
            .ToListAsync();

        decimal ExpenseSum(DateTime start, DateTime endExclusive) => expenseDaily
            .Where(item => item.Date >= start && item.Date < endExclusive).Sum(item => item.Total);

        decimal IncomeSum(DateTime start, DateTime endExclusive) => incomeDaily
            .Where(item => item.Date >= start && item.Date < endExclusive).Sum(item => item.Total);

        var thisMonthExpense = ExpenseSum(monthStart, monthProgressEnd);
        var previousMonthExpense = ExpenseSum(priorMonthStart, previousMonthEnd);
        var yearAgoExpense = ExpenseSum(yearAgoStart, yearAgoEnd);
        var thisMonthIncome = IncomeSum(monthStart, monthProgressEnd);
        var previousMonthIncome = IncomeSum(priorMonthStart, previousMonthEnd);
        var yearAgoIncome = IncomeSum(yearAgoStart, yearAgoEnd);

        var categories = await _db.Expenses
            .Where(expense => expense.UserId == userId && expense.ExpenseDate >= yearAgoStart
                && expense.ExpenseDate < monthProgressEnd && expense.Category.Name.ToLower() != "to cash")
            .GroupBy(expense => expense.Category.Name)
            .Select(group => new CategoryInsightRow
            {
                Name = group.Key ?? "Category",
                Current = group.Where(expense => expense.ExpenseDate >= monthStart).Sum(expense => (decimal?)expense.Amount) ?? 0,
                Previous = group.Where(expense => expense.ExpenseDate >= priorMonthStart && expense.ExpenseDate < previousMonthEnd)
                    .Sum(expense => (decimal?)expense.Amount) ?? 0,
                YearAgo = group.Where(expense => expense.ExpenseDate >= yearAgoStart && expense.ExpenseDate < yearAgoEnd)
                    .Sum(expense => (decimal?)expense.Amount) ?? 0
            })
            .Where(item => item.Current > 0 || item.Previous > 0 || item.YearAgo > 0)
            .OrderByDescending(item => item.Current)
            .Take(8)
            .ToListAsync();

        var trend = Enumerable.Range(0, 12)
            .Select(offset => monthStart.AddMonths(offset - 11))
            .Select(start => new MonthlyInsightPoint
            {
                Label = start.ToString("MMM yy"),
                Income = IncomeSum(start, start.AddMonths(1)),
                Expense = ExpenseSum(start, start.AddMonths(1))
            })
            .ToList();

        var completedMonths = trend.Take(11).Select(point => point.Expense).ToList();
        var recentMonths = completedMonths.TakeLast(3).ToList();
        var forecast = recentMonths.Count == 0 ? 0 : recentMonths.Average();
        var forecastDeviation = recentMonths.Count < 2
            ? forecast * .2m
            : (decimal)Math.Sqrt((double)recentMonths.Average(value => (value - forecast) * (value - forecast)));

        var anomalyExpenses = await _db.Expenses
            .Where(expense => expense.UserId == userId && expense.ExpenseDate >= anomalyStart
                && expense.ExpenseDate < monthProgressEnd && expense.Category.Name.ToLower() != "to cash")
            .Select(expense => new
            {
                expense.Id,
                expense.Amount,
                expense.ExpenseDate,
                expense.Description,
                Category = expense.Category.Name!
            })
            .ToListAsync();
        var anomalyRows = anomalyExpenses
            .GroupBy(item => item.Category)
            .SelectMany(group =>
            {
                var average = group.Average(item => item.Amount);
                return group.Where(item => item.Amount >= Math.Max(average * 2.5m, 1000m))
                    .Select(item => new UnusualExpenseRow
                    {
                        Id = item.Id,
                        Date = item.ExpenseDate,
                        Category = group.Key,
                        Description = item.Description,
                        Amount = item.Amount,
                        CategoryAverage = average
                    });
            })
            .OrderByDescending(item => item.Amount)
            .Take(5)
            .ToList();

        var currentBudgets = await _db.Budgets
            .Include(budget => budget.Category)
            .Where(budget => budget.UserId == userId
                && budget.PeriodStart <= today
                && budget.PeriodEnd >= today
                && budget.Category.Name.ToLower() != "to cash")
            .ToListAsync();
        var budgetRows = currentBudgets.Select(budget =>
        {
            var limit = budget.Amount + _budgets.GetCarryover(budget, userId);
            var periodDays = (budget.PeriodEnd.Date - budget.PeriodStart.Date).Days + 1;
            var elapsedDays = Math.Clamp((today.Date - budget.PeriodStart.Date).Days + 1, 0, periodDays);
            return new BudgetPacingRow
            {
                Category = budget.Category?.Name ?? "Category",
                Spent = _budgets.GetActualSpending(budget, userId),
                Limit = limit,
                ExpectedByToday = periodDays > 0 ? limit * elapsedDays / periodDays : limit
            };
        }).OrderByDescending(row => row.AheadOfPace).ThenByDescending(row => row.UsedPercent).ToList();

        var accounts = await _db.Accounts.Where(account => account.UserId == userId).ToListAsync();
        var currentBalance = accounts.Where(account => account.IsActive).Sum(account => account.CurrentBalance);
        var previousMonthBalance = await BalanceAt(userId, monthStart, accounts);
        var previousYearBalance = await BalanceAt(userId, yearAgoStart, accounts);
        var recurringPeriodStart = priorMonthStart;
        var currentRecurringSpend = await _db.Expenses.Where(expense => expense.UserId == userId
            && expense.Description != null && expense.Description.StartsWith("[Recurring]")
            && expense.ExpenseDate >= monthStart && expense.ExpenseDate < monthProgressEnd
            && expense.Category.Name.ToLower() != "to cash").SumAsync(expense => (decimal?)expense.Amount) ?? 0;
        var previousRecurringSpend = await _db.Expenses.Where(expense => expense.UserId == userId
            && expense.Description != null && expense.Description.StartsWith("[Recurring]")
            && expense.ExpenseDate >= recurringPeriodStart && expense.ExpenseDate < previousMonthEnd
            && expense.Category.Name.ToLower() != "to cash").SumAsync(expense => (decimal?)expense.Amount) ?? 0;
        var upcoming = await GetUpcoming(userId, today, today.AddDays(30));
        var expectedItems = await _db.ExpectedCashFlows
            .Include(item => item.Account)
            .Where(item => item.UserId == userId && item.ExpectedDate <= today.AddDays(30))
            .OrderBy(item => item.ExpectedDate)
            .ToListAsync();
        upcoming.AddRange(expectedItems
            .Where(item => item.ExpectedDate.Date >= today)
            .Select(item => new ForecastEventRow
            {
                Date = item.ExpectedDate,
                Description = item.Description,
                Amount = item.Amount,
                IsIncome = item.Type == TransactionType.Income,
                Source = "Expected item"
            }));
        upcoming.AddRange(currentBudgets
            .Where(budget => budget.PeriodEnd.Date >= today && budget.PeriodEnd.Date <= today.AddDays(30))
            .Select(budget =>
            {
                var limit = budget.Amount + _budgets.GetCarryover(budget, userId);
                var spent = _budgets.GetActualSpending(budget, userId);
                return new ForecastEventRow
                {
                    Date = budget.PeriodEnd.Date,
                    Description = $"{budget.Category?.Name ?? "Category"} remaining budget allowance",
                    Amount = Math.Max(0, limit - spent),
                    IsIncome = false,
                    Source = "If remaining budget is spent"
                };
            })
            .Where(item => item.Amount > 0));
        upcoming = upcoming.OrderBy(item => item.Date).ToList();

        return View(new InsightsViewModel
        {
            AsOfDate = today,
            CurrentMonthExpense = thisMonthExpense,
            PreviousMonthExpense = previousMonthExpense,
            YearAgoExpense = yearAgoExpense,
            CurrentMonthIncome = thisMonthIncome,
            PreviousMonthIncome = previousMonthIncome,
            YearAgoIncome = yearAgoIncome,
            CurrentSavingsRate = SavingsRate(thisMonthIncome, thisMonthExpense),
            PreviousSavingsRate = SavingsRate(previousMonthIncome, previousMonthExpense),
            YearAgoSavingsRate = SavingsRate(yearAgoIncome, yearAgoExpense),
            CurrentBalance = currentBalance,
            PreviousMonthBalance = previousMonthBalance,
            PreviousYearBalance = previousYearBalance,
            CurrentRecurringSpend = currentRecurringSpend,
            PreviousRecurringSpend = previousRecurringSpend,
            ForecastMonthlySpend = forecast,
            ForecastLow = Math.Max(0, forecast - forecastDeviation),
            ForecastHigh = forecast + forecastDeviation,
            MonthlyTrend = trend,
            Categories = categories,
            Budgets = budgetRows,
            UnusualExpenses = anomalyRows,
            Upcoming = upcoming,
            ExpectedItems = expectedItems,
            Accounts = accounts.Where(account => account.IsActive).OrderBy(account => account.Name).ToList()
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddExpected(ExpectedCashFlow input)
    {
        if (!Enum.IsDefined(input.Type)) ModelState.AddModelError(nameof(input.Type), "Choose income or expense.");
        if (input.Amount <= 0) ModelState.AddModelError(nameof(input.Amount), "Amount must be greater than zero.");
        if (input.ExpectedDate.Date < DateTime.Today) ModelState.AddModelError(nameof(input.ExpectedDate), "Choose today or a future date.");
        if (input.AccountId.HasValue && !await _db.Accounts.AnyAsync(account => account.Id == input.AccountId
            && account.UserId == UserId && account.IsActive))
            ModelState.AddModelError(nameof(input.AccountId), "Choose one of your active accounts.");

        if (!ModelState.IsValid)
        {
            TempData["InsightsError"] = string.Join(" · ", ModelState.Values
                .SelectMany(value => value.Errors)
                .Select(error => error.ErrorMessage)
                .Where(message => !string.IsNullOrWhiteSpace(message)));
            return RedirectToAction(nameof(Index));
        }

        input.Id = 0;
        input.UserId = UserId;
        input.Description = input.Description.Trim();
        input.ExpectedDate = input.ExpectedDate.Date;
        _db.ExpectedCashFlows.Add(input);
        await _db.SaveChangesAsync();
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteExpected(int id)
    {
        var item = await _db.ExpectedCashFlows.FirstOrDefaultAsync(flow => flow.Id == id && flow.UserId == UserId);
        if (item == null) return NotFound();
        _db.ExpectedCashFlows.Remove(item);
        await _db.SaveChangesAsync();
        return RedirectToAction(nameof(Index));
    }

    private async Task<decimal> BalanceAt(string userId, DateTime before, List<Account> accounts)
    {
        var relevantAccounts = accounts.Where(account => account.IsActive && account.CreatedOn < before).ToList();
        if (relevantAccounts.Count == 0) return 0;

        var accountIds = relevantAccounts.Select(account => account.Id).ToList();
        var balance = relevantAccounts.Sum(account => account.InitialBalance);
        balance += await _db.Incomes.Where(item => item.UserId == userId && item.AccountId.HasValue
            && accountIds.Contains(item.AccountId.Value) && item.IncomeDate < before).SumAsync(item => (decimal?)item.Amount) ?? 0;
        balance -= await _db.Expenses.Include(item => item.Category).Where(item => item.UserId == userId
            && item.AccountId.HasValue && accountIds.Contains(item.AccountId.Value)
            && item.ExpenseDate < before && item.Category.Name.ToLower() != "to cash").SumAsync(item => (decimal?)item.Amount) ?? 0;
        balance += await _db.AccountReconciliations.Where(item => item.UserId == userId && accountIds.Contains(item.AccountId)
            && item.CreatedOn < before).SumAsync(item => (decimal?)item.Adjustment) ?? 0;

        var openingObligations = await _db.TrackedObligations.Where(item => item.UserId == userId
            && item.OpeningAccountId.HasValue && accountIds.Contains(item.OpeningAccountId.Value)
            && item.CreatedOn < before).Select(item => new { item.Kind, item.Principal }).ToListAsync();
        balance += openingObligations.Sum(item => item.Kind == ObligationKind.Debt ? item.Principal : -item.Principal);

        var payments = await _db.ObligationPayments.Include(item => item.TrackedObligation)
            .Where(item => item.UserId == userId && accountIds.Contains(item.AccountId) && item.PaymentDate < before)
            .Select(item => new { item.Amount, item.TrackedObligation.Kind }).ToListAsync();
        balance += payments.Sum(item => item.Kind == ObligationKind.Debt ? -item.Amount : item.Amount);

        return balance;
    }

    private async Task<List<ForecastEventRow>> GetUpcoming(string userId, DateTime start, DateTime end)
    {
        var events = new List<ForecastEventRow>();
        var rules = await _db.RecurringTransactions.Where(rule => rule.UserId == userId && rule.IsActive).ToListAsync();
        foreach (var rule in rules)
        {
            var next = rule.LastProcessedDate.HasValue
                ? AddFrequency(rule.LastProcessedDate.Value, rule.Frequency)
                : rule.StartDate;
            if (next.Date < start.Date) next = AdvanceTo(next, start.Date, rule.Frequency);
            for (var occurrence = 0; occurrence < 40; occurrence++)
            {
                if (next.Date >= start && next.Date <= end
                    && (!rule.EndDate.HasValue || next.Date <= rule.EndDate.Value.Date))
                    events.Add(new ForecastEventRow
                    {
                        Date = next,
                        Description = rule.Description ?? "Recurring transaction",
                        Amount = rule.Amount,
                        IsIncome = rule.Type == TransactionType.Income,
                        Source = "Recurring rule"
                    });
                if (next.Date > end || rule.EndDate.HasValue && next.Date > rule.EndDate.Value.Date) break;
                next = AddFrequency(next, rule.Frequency);
            }
        }

        var subscriptions = await _db.Subscriptions.Where(item => item.UserId == userId && item.IsActive
            && item.NextDueDate <= end).ToListAsync();
        foreach (var subscription in subscriptions)
        {
            var next = subscription.NextDueDate;
            for (var occurrence = 0; occurrence < 12 && next.Date <= end; occurrence++)
            {
                if (next.Date >= start)
                    events.Add(new ForecastEventRow
                    {
                        Date = next,
                        Description = subscription.Name,
                        Amount = subscription.Amount,
                        IsIncome = false,
                        Source = "Subscription"
                    });
                next = subscription.Frequency switch
                {
                    BillingFrequency.Weekly => next.AddDays(7),
                    BillingFrequency.Monthly => next.AddMonths(1),
                    BillingFrequency.Quarterly => next.AddMonths(3),
                    _ => next.AddYears(1)
                };
            }
        }

        return events;
    }

    private static DateTime AddFrequency(DateTime date, Frequency frequency) => frequency switch
    {
        Frequency.Daily => date.AddDays(1),
        Frequency.Weekly => date.AddDays(7),
        Frequency.Monthly => date.AddMonths(1),
        Frequency.Yearly => date.AddYears(1),
        _ => DateTime.MaxValue
    };

    private static DateTime AdvanceTo(DateTime occurrence, DateTime start, Frequency frequency)
    {
        if (occurrence >= start) return occurrence;
        return frequency switch
        {
            Frequency.Daily => occurrence.AddDays(Math.Ceiling((start - occurrence).TotalDays)),
            Frequency.Weekly => occurrence.AddDays(Math.Ceiling((start - occurrence).TotalDays / 7) * 7),
            Frequency.Monthly => AdvanceMonths(occurrence, start, 1),
            Frequency.Yearly => AdvanceMonths(occurrence, start, 12),
            _ => occurrence
        };
    }

    private static DateTime AdvanceMonths(DateTime occurrence, DateTime start, int monthStep)
    {
        while (occurrence < start)
            occurrence = occurrence.AddMonths(monthStep);
        return occurrence;
    }

    private static decimal SavingsRate(decimal income, decimal expenses) => income <= 0
        ? 0
        : (income - expenses) / income * 100;
}
