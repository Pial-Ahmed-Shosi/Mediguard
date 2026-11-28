using MediGuard.Data;
using MediGuard.Filters;
using MediGuard.Middlewares;
using MediGuard.Models;
using MediGuard.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Connections;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

var builder = WebApplication.CreateBuilder(args);

// Log to the terminal only. The default Windows EventLog provider is disposed while the host
// shuts down, so any failure logged after that point surfaces as
// "Cannot access a disposed object. Object name: 'EventLogInternal'" instead of the real error.
builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Logging.AddDebug();

// Add MVC View Engine Services with Global Audit Logging Filter (Ticket 48)
builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add<AuditLoggingFilter>();
});

// Antiforgery: AJAX calls (prescription approve / reject) send the token in this header
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "RequestVerificationToken";
});

// Add Memory Cache Service (dashboard KPIs, expiry alerts, branch status)
builder.Services.AddMemoryCache();

// Fetch Connection String from appsettings.json
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found in appsettings.json.");

// Register ApplicationDbContext with Supabase PostgreSQL (Npgsql)
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseNpgsql(connectionString));

// ASP.NET Core Hosted Background Service Registration
builder.Services.AddHostedService<ExpiryScannerHostedService>();

// Configure ASP.NET Core Identity
builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
{
    options.Password.RequireDigit = true;
    options.Password.RequiredLength = 6;
    options.Password.RequireNonAlphanumeric = false;
    options.Password.RequireUppercase = false;
    options.Password.RequireLowercase = false;
    options.User.RequireUniqueEmail = true;
})
.AddEntityFrameworkStores<ApplicationDbContext>()
.AddDefaultTokenProviders();

// --- Register Application Services (Dependency Injection) ---

// Core Services
builder.Services.AddScoped<INotificationService, NotificationService>();
builder.Services.AddScoped<IUserService, UserService>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IDashboardService, DashboardService>();

// Catalog & Category Management Services (Ticket 22)
builder.Services.AddScoped<IMedicineService, MedicineService>();
builder.Services.AddScoped<ICategoryService, CategoryService>();
builder.Services.AddScoped<IManufacturerService, ManufacturerService>();

// Inventory & Batch Management Service (Ticket 23)
builder.Services.AddScoped<IBatchService, BatchService>();

// Inventory Deduction Service (Ticket 30)
builder.Services.AddScoped<IInventoryDeductionService, InventoryDeductionService>();

// File Storage Service (Supabase Storage, with a local-disk fallback) Registration (Ticket 38)
builder.Services.AddHttpClient<SupabaseStorageService>();
builder.Services.AddScoped<LocalStorageService>();
builder.Services.AddScoped<IFileStorageService, FallbackFileStorageService>();
builder.Services.AddScoped<IProfilePhotoStore, LocalProfilePhotoStore>();
builder.Services.AddScoped<IMedicineImageStore, LocalMedicineImageStore>();

// Prescription Management Service (Ticket 39)
builder.Services.AddScoped<IPrescriptionService, PrescriptionService>();

// Customer Shopping Cart Service
builder.Services.AddScoped<ICartService, CartService>();

// Customer Checkout & Order Placement Service
builder.Services.AddScoped<IOrderPlacementService, OrderPlacementService>();

// Walk-in POS Counter Service (Manager only)
builder.Services.AddScoped<IPOSService, POSService>();

// Deliveryman & Order Fulfillment Service (Ticket 40)
builder.Services.AddScoped<IDeliveryService, DeliveryService>();

// Medi+ B2B Order Processing Service (Ticket 41)
builder.Services.AddScoped<IMediPlusB2BService, MediPlusB2BService>();

// B2B Partner API Key Lifecycle Service (Medi+ B2B Module)
builder.Services.AddScoped<IApiKeyService, ApiKeyService>();

// Payment Ledger & Intent Service (Ticket 45)
builder.Services.AddScoped<IPaymentService, PaymentService>();

// Payment Gateway Webhook Listener Service (Ticket 46)
builder.Services.AddScoped<IPaymentWebhookService, PaymentWebhookService>();

// Audit Logging Service & Filter (Ticket 48)
builder.Services.AddScoped<IAuditLogService, AuditLogService>();
builder.Services.AddScoped<AuditLoggingFilter>();

// --- Authentication & Security Configuration ---

// Configure Cookie Authentication
builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "MediGuard.AuthCookie";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.LoginPath = "/Account/Login";
    options.AccessDeniedPath = "/Account/AccessDenied";
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.SlidingExpiration = true;
});

var app = builder.Build();

// Synchronise RBAC reference data (roles, permissions, role-permission grants) on startup.
// Idempotent DML only — never issues DDL, so a shared database is safe.
using (var scope = app.Services.CreateScope())
{
    var loggerFactory = scope.ServiceProvider.GetRequiredService<ILoggerFactory>();
    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
    var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

    try
    {
        await RbacSeeder.SeedAsync(db, roleManager, loggerFactory.CreateLogger("MediGuard.RbacSeeder"));
    }
    catch (Exception ex)
    {
        loggerFactory.CreateLogger("MediGuard.RbacSeeder")
            .LogWarning(ex, "RBAC seeding skipped — database unreachable.");
    }

    if (app.Environment.IsDevelopment())
    {
        try
        {
            await DemoDataSeeder.SeedAsync(db, userManager,
                loggerFactory.CreateLogger("MediGuard.DemoDataSeeder"));
        }
        catch (Exception ex)
        {
            loggerFactory.CreateLogger("MediGuard.DemoDataSeeder")
                .LogWarning(ex, "Demo data seeding skipped.");
        }
    }

    // Ensure every active medicine across ALL pharmacies has a public storefront listing so the
    // customer storefront shows the whole network catalogue, not just the seeded demo pharmacy.
    // Idempotent (only creates missing rows), so it is safe to run on every startup.
    try
    {
        var backfilled = await StorefrontCatalogSync.EnsureAllListingsAsync(db);
        if (backfilled > 0)
        {
            loggerFactory.CreateLogger("MediGuard.Storefront")
                .LogInformation("Backfilled {Count} storefront listing(s) for medicines without a public listing.", backfilled);
        }
    }
    catch (Exception ex)
    {
        loggerFactory.CreateLogger("MediGuard.Storefront")
            .LogWarning(ex, "Storefront listing backfill skipped \u2014 database unreachable.");
    }
}

// Configure the HTTP request pipeline
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

// Enable Authentication & Authorization
app.UseAuthentication();
app.UseAuthorization();

// Enable Custom Security / Tenant & RBAC Middleware
app.UseMiddleware<TenantRbacMiddleware>();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

// A second copy of the app cannot share the port: report that in one line instead of letting the
// Kestrel stack trace look like a code failure. The URL is read up front because the host (and the
// configuration it resolves) is already disposed by the time the bind failure surfaces.
var startupUrl = app.Configuration["urls"] ?? "the configured address";

try
{
    app.Run();
}
catch (IOException ex) when (ex.InnerException is AddressInUseException)
{
    Console.Error.WriteLine(
        $"\nMediGuard did not start: {startupUrl} is already in use by another process.\n" +
        "Another copy of this app is still running. Free the port, then start again:\n" +
        "  Get-NetTCPConnection -State Listen -LocalPort 5251 | Select-Object -ExpandProperty OwningProcess | ForEach-Object { Stop-Process -Id $_ -Force }\n");

    Environment.ExitCode = 1;
}