using ExpenseTracker.Models.Entities;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace ExpenseTracker.Data
{
    public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
    {
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options)
        {
        }
        public DbSet<Category> Categories { get; set; }
        public DbSet<Expense> Expenses { get; set; }
        public DbSet<IncomeCategory> IncomeCategories { get; set; }
        public DbSet<Income> Incomes { get; set; }
        public DbSet<RecurringTransaction> RecurringTransactions { get; set; }
        public DbSet<RecurringTransactionOccurrence> RecurringTransactionOccurrences { get; set; }
        public DbSet<Budget> Budgets { get; set; }
        public DbSet<Account> Accounts { get; set; }
        public DbSet<AccountReconciliation> AccountReconciliations { get; set; }
        public DbSet<TransactionImportBatch> TransactionImportBatches { get; set; }
        public DbSet<SavingsGoal> SavingsGoals { get; set; }
        public DbSet<SavingsGoalContribution> SavingsGoalContributions { get; set; }
        public DbSet<TrackedObligation> TrackedObligations { get; set; }
        public DbSet<ObligationPayment> ObligationPayments { get; set; }
        public DbSet<Subscription> Subscriptions { get; set; }
        public DbSet<ExpectedCashFlow> ExpectedCashFlows { get; set; }

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);

            builder.Entity<RecurringTransactionOccurrence>()
                .HasIndex(occurrence => new { occurrence.RecurringTransactionId, occurrence.ScheduledDate })
                .IsUnique();

            builder.Entity<RecurringTransactionOccurrence>()
                .HasOne<RecurringTransaction>()
                .WithMany()
                .HasForeignKey(occurrence => occurrence.RecurringTransactionId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.Entity<RecurringTransactionOccurrence>()
                .HasOne(occurrence => occurrence.User)
                .WithMany()
                .HasForeignKey(occurrence => occurrence.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.Entity<Budget>()
                .HasIndex(budget => new { budget.UserId, budget.CategoryId, budget.PeriodStart, budget.PeriodEnd })
                .IsUnique();

            builder.Entity<Expense>()
                .HasIndex(expense => new { expense.UserId, expense.ExpenseDate });

            builder.Entity<Income>()
                .HasIndex(income => new { income.UserId, income.IncomeDate });

            builder.Entity<AccountReconciliation>()
                .HasOne(reconciliation => reconciliation.Account)
                .WithMany()
                .HasForeignKey(reconciliation => reconciliation.AccountId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.Entity<AccountReconciliation>()
                .HasIndex(reconciliation => new { reconciliation.UserId, reconciliation.AccountId, reconciliation.CreatedOn });

            builder.Entity<TransactionImportBatch>()
                .HasIndex(batch => new { batch.UserId, batch.CreatedOn });

            builder.Entity<Expense>()
                .HasOne<TransactionImportBatch>()
                .WithMany()
                .HasForeignKey(expense => expense.ImportBatchId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.Entity<SavingsGoalContribution>().HasOne(item => item.SavingsGoal).WithMany(goal => goal.Contributions).HasForeignKey(item => item.SavingsGoalId).OnDelete(DeleteBehavior.Cascade);
            builder.Entity<ObligationPayment>().HasOne(item => item.TrackedObligation).WithMany(obligation => obligation.Payments).HasForeignKey(item => item.TrackedObligationId).OnDelete(DeleteBehavior.Cascade);
            builder.Entity<ObligationPayment>().HasOne(item => item.Account).WithMany().HasForeignKey(item => item.AccountId).OnDelete(DeleteBehavior.Restrict);
            builder.Entity<TrackedObligation>().HasOne(item => item.OpeningAccount).WithMany().HasForeignKey(item => item.OpeningAccountId).OnDelete(DeleteBehavior.Restrict);
            builder.Entity<Subscription>().HasOne(item => item.Account).WithMany().HasForeignKey(item => item.AccountId).OnDelete(DeleteBehavior.SetNull);
            builder.Entity<ExpectedCashFlow>().HasOne(item => item.Account).WithMany().HasForeignKey(item => item.AccountId).OnDelete(DeleteBehavior.SetNull);
            builder.Entity<ExpectedCashFlow>().HasIndex(item => new { item.UserId, item.ExpectedDate });

            builder.Entity<Income>()
                .HasOne<TransactionImportBatch>()
                .WithMany()
                .HasForeignKey(income => income.ImportBatchId)
                .OnDelete(DeleteBehavior.Restrict);
        }
    }
}
