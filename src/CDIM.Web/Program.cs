using CDIM.Infrastructure;
using Microsoft.AspNetCore.Authentication.Cookies;

var builder = WebApplication.CreateBuilder(args);

// ── MVC ──────────────────────────────────────────────────────────────────────
builder.Services.AddControllersWithViews(options =>
{
    // Records Package Configuration changes into Change History
    options.Filters.Add<CDIM.Web.Filters.PackageChangeLogFilter>();
    options.Filters.Add<CDIM.Web.Filters.PackageAuditFilter>();   // audit log: approvals, uploads, manual pickup, SFTP tests
    // Sidebar "Approvals" badge on every screen
    options.Filters.Add<CDIM.Web.Filters.PendingApprovalsBadgeFilter>();
    // Role / client access: blocks screens, clients, packages and activities the signed-in user may not use
    options.Filters.Add<CDIM.Web.Filters.ClientAccessFilter>();
});

// ── Authentication ────────────────────────────────────────────────────────────
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath         = "/Auth/Login";
        options.LogoutPath        = "/Auth/Logout";
        options.AccessDeniedPath  = "/Auth/AccessDenied";
        options.ExpireTimeSpan    = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
        options.Cookie.HttpOnly   = true;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.Cookie.SameSite   = SameSiteMode.Lax;
    });

builder.Services.AddAuthorization();

// ── Anti-forgery ──────────────────────────────────────────────────────────────
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-CSRF-TOKEN";
});

// ── HttpContext accessor ───────────────────────────────────────────────────────
builder.Services.AddHttpContextAccessor();

// ── In-memory cache (used by FileProcessingController for processing results) ──
builder.Services.AddMemoryCache();

// ── CDIM Data / Service layer (MySQL + Dapper) ────────────────────────────────
string connectionString = builder.Configuration.GetConnectionString("CdimDb")
    ?? throw new InvalidOperationException(
        "Connection string 'CdimDb' is missing from appsettings.json.");

builder.Services.AddCdimServices(connectionString);

// ─────────────────────────────────────────────────────────────────────────────
var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Dashboard}/{action=Index}/{id?}");

app.Run();
