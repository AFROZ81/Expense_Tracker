using ExpenseTracker.Data;
using ExpenseTracker.Models.Entities;

namespace ExpenseTracker.Services
{
    public interface IAccountBalanceService
    {
        Account Adjust(string userId, int? accountId, decimal delta, bool requireActive = false);
    }

    public sealed class AccountBalanceService : IAccountBalanceService
    {
        private readonly ApplicationDbContext _context;

        public AccountBalanceService(ApplicationDbContext context)
        {
            _context = context;
        }

        public Account Adjust(string userId, int? accountId, decimal delta, bool requireActive = false)
        {
            if (!accountId.HasValue)
                throw new InvalidOperationException("A payment account is required for this balance adjustment.");

            var query = _context.Accounts.Where(account => account.Id == accountId.Value && account.UserId == userId);
            if (requireActive)
                query = query.Where(account => account.IsActive);

            var account = query.FirstOrDefault();
            if (account == null)
                throw new InvalidOperationException("The account was not found for this user.");

            account.CurrentBalance += delta;
            return account;
        }
    }
}
