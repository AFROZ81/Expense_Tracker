using ExpenseTracker.Data;
using ExpenseTracker.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace ExpenseTracker.Services
{
    public interface IRecurringTransactionService
    {
        Task ProcessPendingTransactions(CancellationToken cancellationToken = default);
    }

    public sealed class RecurringTransactionService : IRecurringTransactionService
    {
        private readonly ApplicationDbContext _context;
        private readonly IAccountBalanceService _balances;
        private readonly ILogger<RecurringTransactionService> _logger;

        public RecurringTransactionService(
            ApplicationDbContext context,
            IAccountBalanceService balances,
            ILogger<RecurringTransactionService> logger)
        {
            _context = context;
            _balances = balances;
            _logger = logger;
        }

        public async Task ProcessPendingTransactions(CancellationToken cancellationToken = default)
        {
            var ruleIds = await _context.RecurringTransactions
                .Where(rule => rule.IsActive)
                .Select(rule => rule.Id)
                .ToListAsync(cancellationToken);

            foreach (var ruleId in ruleIds)
            {
                while (await ProcessNextOccurrence(ruleId, cancellationToken))
                {
                    // Process each due occurrence in its own transaction.
                }
            }
        }

        private async Task<bool> ProcessNextOccurrence(int ruleId, CancellationToken cancellationToken)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
            var rule = await _context.RecurringTransactions
                .FirstOrDefaultAsync(item => item.Id == ruleId && item.IsActive, cancellationToken);
            if (rule == null) return false;

            var scheduledDate = GetNextRunDate(rule);
            var now = DateTime.Now;
            if (scheduledDate > now) return false;

            if (rule.EndDate.HasValue && scheduledDate.Date > rule.EndDate.Value.Date)
            {
                rule.IsActive = false;
                await _context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return false;
            }

            var alreadyProcessed = await _context.RecurringTransactionOccurrences
                .AnyAsync(occurrence => occurrence.RecurringTransactionId == rule.Id
                    && occurrence.ScheduledDate == scheduledDate, cancellationToken);
            if (alreadyProcessed)
            {
                rule.LastProcessedDate = scheduledDate;
                await _context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return true;
            }

            var accountIsValid = await _context.Accounts.AnyAsync(account => account.Id == rule.AccountId
                && account.UserId == rule.UserId && account.IsActive, cancellationToken);
            var expenseCategory = rule.Type == TransactionType.Expense
                ? await _context.Categories.FirstOrDefaultAsync(category => category.Id == rule.CategoryId
                    && category.UserId == rule.UserId && category.IsActive, cancellationToken)
                : null;
            var incomeCategoryExists = rule.Type == TransactionType.Income
                && await _context.IncomeCategories.AnyAsync(category => category.Id == rule.CategoryId
                    && category.UserId == rule.UserId && category.IsActive, cancellationToken);
            var categoryIsValid = expenseCategory != null || incomeCategoryExists;

            if (!accountIsValid || !categoryIsValid || string.IsNullOrWhiteSpace(rule.UserId))
            {
                rule.IsActive = false;
                _logger.LogWarning("Recurring rule {RuleId} was paused because its account or category is unavailable.", rule.Id);
                await _context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return false;
            }

            if (rule.Type == TransactionType.Expense)
            {
                _context.Expenses.Add(new Expense
                {
                    Description = "[Recurring] " + rule.Description,
                    Amount = rule.Amount,
                    ExpenseDate = scheduledDate,
                    CategoryId = rule.CategoryId,
                    AccountId = rule.AccountId,
                    UserId = rule.UserId
                });
                _balances.Adjust(rule.UserId, rule.AccountId, -rule.Amount, requireActive: true);

                if (string.Equals(expenseCategory!.Name, "To Cash", StringComparison.OrdinalIgnoreCase))
                {
                    var cashAccount = await _context.Accounts.FirstOrDefaultAsync(account => account.UserId == rule.UserId
                        && account.Type == AccountType.Cash && account.IsActive, cancellationToken);
                    if (cashAccount == null)
                    {
                        cashAccount = new Account
                        {
                            Name = "Cash",
                            Type = AccountType.Cash,
                            InitialBalance = 0,
                            CurrentBalance = 0,
                            UserId = rule.UserId,
                            IsActive = true
                        };
                        _context.Accounts.Add(cashAccount);
                        await _context.SaveChangesAsync(cancellationToken);
                    }
                    _balances.Adjust(rule.UserId, cashAccount.Id, rule.Amount, requireActive: true);
                }
            }
            else
            {
                _context.Incomes.Add(new Income
                {
                    Description = "[Recurring] " + rule.Description,
                    Amount = rule.Amount,
                    IncomeDate = scheduledDate,
                    IncomeCategoryId = rule.CategoryId,
                    AccountId = rule.AccountId,
                    UserId = rule.UserId
                });
                _balances.Adjust(rule.UserId, rule.AccountId, rule.Amount, requireActive: true);
            }

            _context.RecurringTransactionOccurrences.Add(new RecurringTransactionOccurrence
            {
                RecurringTransactionId = rule.Id,
                ScheduledDate = scheduledDate,
                UserId = rule.UserId
            });
            rule.LastProcessedDate = scheduledDate;

            try
            {
                await _context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return true;
            }
            catch (DbUpdateException)
            {
                await transaction.RollbackAsync(cancellationToken);
                _context.ChangeTracker.Clear();
                var anotherWorkerCommitted = await _context.RecurringTransactionOccurrences
                    .AnyAsync(occurrence => occurrence.RecurringTransactionId == ruleId
                        && occurrence.ScheduledDate == scheduledDate, cancellationToken);
                if (!anotherWorkerCommitted) throw;

                _logger.LogInformation("Recurring occurrence {RuleId} at {ScheduledDate} was already committed by another worker.",
                    ruleId, scheduledDate);
                return true;
            }
        }

        private static DateTime GetNextRunDate(RecurringTransaction rule)
        {
            var baseDate = rule.LastProcessedDate ?? rule.StartDate;
            if (rule.LastProcessedDate == null) return rule.StartDate;

            return rule.Frequency switch
            {
                Frequency.Daily => baseDate.AddDays(1),
                Frequency.Weekly => baseDate.AddDays(7),
                Frequency.Monthly => baseDate.AddMonths(1),
                Frequency.Yearly => baseDate.AddYears(1),
                _ => DateTime.MaxValue
            };
        }
    }
}
