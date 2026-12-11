using ExpenseTracker.Data;
using ExpenseTracker.Models.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.AspNetCore.Localization;
using Microsoft.EntityFrameworkCore;
using ExpenseTracker.Services;
using System.Globalization;

var builder = WebApplication.CreateBuilder(args);

var indianCulture = new CultureInfo("en-IN");
builder.Services.Configure<RequestLocalizationOptions>(options =>
{
    options.DefaultRequestCulture = new RequestCulture(indianCulture);
    options.SupportedCultures = new[] { indianCulture };
    options.SupportedUICultures = new[] { indianCulture };
    options.RequestCultureProviders.Clear();
});

// Add services to the container
builder.Services.AddControllersWithViews(options =>
{
    // Entities use non-nullable navigation properties (e.g. Expense.Category) that are
    // never posted from forms. Without this, model binding treats them as implicitly
    // [Required] and every create/edit POST fails validation with a hidden error.
    options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
});
builder.Services.AddMemoryCache();

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("DefaultConnection")
    )
);

builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
{
    options.Password.RequireDigit = false;
    options.Password.RequiredLength = 8;
    options.Password.RequireNonAlphanumeric = false;
    options.Password.RequireUppercase = false;
    options.Password.RequireLowercase = false;
    options.Lockout.AllowedForNewUsers = true;
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
})
.AddEntityFrameworkStores<ApplicationDbContext>()
.AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Account/Login";
    options.AccessDeniedPath = "/Account/AccessDenied";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.ExpireTimeSpan = TimeSpan.FromDays(3650);
    options.SlidingExpiration = true;
});

builder.Services.AddScoped<IRecurringTransactionService, RecurringTransactionService>();
builder.Services.AddScoped<IAccountBalanceService, AccountBalanceService>();
builder.Services.AddScoped<IBudgetCalculationService, BudgetCalculationService>();
builder.Services.AddHostedService<RecurringTransactionWorker>();

var app = builder.Build();
app.UseRequestLocalization();

// Configure the HTTP request pipeline
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();

// PWA: serve the manifest with its proper MIME type, and keep the manifest and
// service worker revalidated so installations pick up new versions promptly.
var staticContentTypes = new FileExtensionContentTypeProvider();
staticContentTypes.Mappings[".webmanifest"] = "application/manifest+json";

app.UseStaticFiles(new StaticFileOptions
{
    ContentTypeProvider = staticContentTypes,
    OnPrepareResponse = ctx =>
    {
        var fileName = ctx.File.Name;
        if (fileName.Equals("sw.js", StringComparison.OrdinalIgnoreCase) ||
            fileName.EndsWith(".webmanifest", StringComparison.OrdinalIgnoreCase))
        {
            ctx.Context.Response.Headers.CacheControl = "no-cache";
        }
    }
});

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

// Development-only demo account. Never create a known credential in production.
if (app.Environment.IsDevelopment())
{
    using var scope = app.Services.CreateScope();
    var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    if (!await userManager.Users.AnyAsync())
    {
        var demoUser = new ApplicationUser
        {
            UserName = "demo@example.com",
            Email = "demo@example.com",
            FullName = "Demo User",
            EmailConfirmed = true
        };
        var result = await userManager.CreateAsync(demoUser, "Demo@123");
        if (result.Succeeded)
        {
            await userManager.AddClaimAsync(demoUser, new System.Security.Claims.Claim("FullName", "Demo User"));
        }
        else
        {
            logger.LogWarning("Development demo account seed failed. Identity error codes: {ErrorCodes}",
                string.Join(",", result.Errors.Select(error => error.Code)));
        }
    }
}

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
