# Expense Tracker

Expense Tracker is a personal finance app built with ASP.NET Core MVC. It helps each user record income and expenses, manage accounts and budgets, and plan upcoming financial activity. The interface is responsive, uses Indian rupee formatting, and can be installed as a Progressive Web App (PWA).

## Features

- **Dashboard:** account balance, monthly income and expenses, spending trend chart, category chart, wallets, and budget health.
- **Transactions:** create and manage expenses and income, organize them with separate categories, search and filter activity, bulk update records, and export activity to CSV.
- **Excel import:** download a template, preview and validate an `.xlsx` workbook, then confirm the import. The limit is 1,000 data rows and 2 MB. Required columns: `Date`, `Category`, `Account`, `Amount`. Optional column: `Description`. Dates must not be in the future; category and account names must match active items belonging to the signed-in user.
- **Accounts:** manage wallets, inspect account activity, and reconcile a balance by recording the actual balance and a reason for the adjustment.
- **Budgets:** set category budgets with flexible periods and rollover options.
- **Recurring transactions:** schedule income or expenses daily, weekly, monthly, or yearly. A hosted background worker checks for due occurrences every minute while the app is running.
- **Reports:** review monthly category spending and export a formatted Excel report; generate a full report for a date range.
- **Insights and forecasts:** compare periods, review spending patterns and unusual expenses, see a 30-day projection, and record expected cash flow.
- **Planning:** track savings goals and contributions, debts and lent money with payments, and subscriptions with renewal dates.
- **Profile:** manage profile settings, change password, and export personal data.
- **Privacy and accounts:** ASP.NET Core Identity authentication and user-scoped financial records. Registration creates a `To Cash` transfer category; users add their own active account and spending categories.
- **Themes and mobile UI:** system appearance support plus Light, Parchment, Dark, and Onyx themes; responsive layouts for phone and desktop.
- **PWA:** installable app shell with an offline fallback. The service worker caches public static assets only; signed-in pages and financial records are not cached for offline use.

Amounts are displayed in Indian rupees (₹) using the `en-IN` culture. The application stores monetary values as decimals; it does not support multiple currencies.

## Technology

- .NET 10 and ASP.NET Core MVC
- Entity Framework Core 10 with SQL Server
- ASP.NET Core Identity
- ClosedXML for Excel workbooks
- Bootstrap, jQuery, Chart.js, and Lucide icons

## Requirements

- .NET 10 SDK
- SQL Server (LocalDB, SQL Server Express, or a SQL Server instance)

## Run locally

Commands below run from the `ExpenseTracker` directory (the directory containing `ExpenseTracker.csproj` and `dotnet-tools.json`).

1. Restore project dependencies and the repository's local Entity Framework tool:

   ```sh
   dotnet restore
   dotnet tool restore
   ```

2. Configure `ConnectionStrings:DefaultConnection`. The project-local `appsettings.json` is git-ignored. For local development, use .NET user secrets:

   ```sh
   dotnet user-secrets init
   dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=YOUR_SERVER;Database=ExpenseTrackerDb;Integrated Security=True;Encrypt=True;TrustServerCertificate=True;MultipleActiveResultSets=True"
   ```

   Replace `YOUR_SERVER` with your SQL Server instance (for example, `localhost\\SQLEXPRESS` or `(localdb)\\MSSQLLocalDB`). `TrustServerCertificate=True` is for local development only. Alternatively, set the `ConnectionStrings__DefaultConnection` environment variable.

3. Apply the database migrations:

   ```sh
   dotnet ef database update
   ```

4. Start the app:

   ```sh
   dotnet run
   ```

   The launch profiles use `http://localhost:5015` and `https://localhost:7139`.

5. Register an account, or use the development demo account when it has been seeded:

   | Email | Password |
   | --- | --- |
   | `demo@example.com` | `Demo@123` |

   The demo account is created only in Development and only when the database has no users. It starts without an active account, so add one before recording transactions.

## Database migrations

When an entity or database mapping changes, create and apply a migration:

```sh
dotnet ef migrations add DescriptiveMigrationName
dotnet ef database update
```

The application does not apply migrations automatically at startup. Review migrations and back up production data before applying schema changes.

## Useful commands

| Task | Command |
| --- | --- |
| Restore packages | `dotnet restore` |
| Restore local tools | `dotnet tool restore` |
| Build | `dotnet build` |
| Run | `dotnet run` |
| Run with HTTPS launch profile | `dotnet run --launch-profile https` |
| List migrations | `dotnet ef migrations list` |
| Generate migration SQL | `dotnet ef migrations script -o migration.sql` |
| Publish | `dotnet publish -c Release -o publish` |

## Configuration and behavior

- **Database:** `ConnectionStrings:DefaultConnection` is required. Use user secrets or environment variables for credentials; do not commit connection strings containing secrets.
- **Authentication:** registration and login issue persistent HTTP-only cookies with a 10-year sliding expiration. Signing out clears the cookie. Browser cookie policies, data-protection key changes, account security changes, or long inactivity can still require signing in again.
- **Password policy:** minimum length is eight characters; Identity does not require digits, uppercase, lowercase, or symbols. Five consecutive failed attempts trigger a 15-minute lockout.
- **Recurring rules:** the hosted worker polls once per minute and catches up due occurrences. The app process must be running for processing to occur.
- **Data isolation:** financial records are scoped to the authenticated user. The app has no shared accounts or shared budgets.
- **PWA caching:** navigation requests use the network, with the offline page as fallback. Only public static assets are cached; authenticated pages and financial data are not.
- **Development mode:** `ASPNETCORE_ENVIRONMENT=Development` enables the development demo-account seed. Do not rely on this account in production.

## Project layout

```text
Expense_Tracker/
├── ExpenseTracker.slnx
├── LICENSE
├── README.md
└── ExpenseTracker/
    ├── Controllers/    MVC endpoints and feature workflows
    ├── Data/           Entity Framework database context
    ├── Essentials/     Product planning and brand assets (local/ignored)
    ├── Migrations/     Entity Framework schema migrations
    ├── Models/         Database entities and view models
    ├── Services/       Recurring processing, balances, and budgets
    ├── Views/          Razor pages and modal interfaces
    ├── wwwroot/        Styles, scripts, icons, PWA files, and libraries
    ├── Program.cs      Service registration and HTTP pipeline
    └── ExpenseTracker.csproj
```

## Current boundaries

- The app is a server-rendered MVC application; it does not expose a separate public API.
- It supports one currency (₹) and does not connect to banks or payment providers.
- PWA support does not provide offline transaction entry or offline access to financial records.
- Receipt scanning is not backed by an external recognition service.

## License

This project is distributed under the [MIT License](LICENSE). Third-party libraries retain their respective licenses.

## Author

Built and maintained by **Afroz** — [AFROZ81/Expense_Tracker](https://github.com/AFROZ81/Expense_Tracker).
