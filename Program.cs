using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.Text.RegularExpressions;
using BookEase.Data;
using BookEase.Filters;
using BookEase.Services;

var builder = WebApplication.CreateBuilder(args);

static bool LooksLikePlaceholderConnection(string? value)
{
    if (string.IsNullOrWhiteSpace(value)) return true;
    var v = value.Trim();
    return v.Contains("YOUR_SERVER", StringComparison.OrdinalIgnoreCase)
           || v.Contains("YOUR_DATABASE", StringComparison.OrdinalIgnoreCase)
           || v.Contains("YOUR_DB_USER", StringComparison.OrdinalIgnoreCase)
           || v.Contains("YOUR_DB_PASSWORD", StringComparison.OrdinalIgnoreCase)
           || v.Contains("HIDDEN", StringComparison.OrdinalIgnoreCase)
           || v.Contains("REPLACE", StringComparison.OrdinalIgnoreCase);
}

static string ExpandConnectionStringEnvTokens(string connectionString)
{
    // Supports: Password=${BOOKEASE_DB_PASSWORD}
    return Regex.Replace(connectionString, @"\$\{([A-Za-z_][A-Za-z0-9_]*)\}", match =>
    {
        var envName = match.Groups[1].Value;
        var envValue = Environment.GetEnvironmentVariable(envName);
        if (string.IsNullOrWhiteSpace(envValue))
        {
            throw new InvalidOperationException(
                $"Environment variable '{envName}' is required by DefaultConnection but was not found.");
        }

        return envValue;
    });
}

static string ResolveDefaultConnectionString(IConfiguration configuration)
{
    var candidates = new[]
    {
        configuration.GetConnectionString("DefaultConnection"),
        configuration["ConnectionStrings:DefaultConnection"],
        configuration["DefaultConnection"],
        configuration["SQLCONNSTR_DefaultConnection"]
    };

    var resolved = candidates.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c));
    if (string.IsNullOrWhiteSpace(resolved))
    {
        throw new InvalidOperationException(
            "DefaultConnection is missing or still set to placeholder values. " +
            "Set a real production connection string via appsettings.Production.json " +
            "or environment variable ConnectionStrings__DefaultConnection.");
    }

    var expanded = ExpandConnectionStringEnvTokens(resolved);
    if (LooksLikePlaceholderConnection(expanded))
    {
        throw new InvalidOperationException(
            "DefaultConnection is still using placeholder values. " +
            "Set a valid connection string or required environment variables.");
    }

    return expanded;
}

// Add services to the container.
builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add<ForcePasswordChangeFilter>();
});

// Add cookie + Google authentication
var authBuilder = builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.AccessDeniedPath = "/Account/Login";
        options.ExpireTimeSpan = TimeSpan.FromMinutes(30);
        options.SlidingExpiration = true;
    });

static bool HasRealSecret(string? value)
{
    if (string.IsNullOrWhiteSpace(value)) return false;
    var v = value.Trim();
    return !v.Contains("HIDDEN", StringComparison.OrdinalIgnoreCase)
           && !v.Contains("REPLACE", StringComparison.OrdinalIgnoreCase)
           && !v.Contains("YOUR_", StringComparison.OrdinalIgnoreCase);
}

var googleClientId = builder.Configuration["GoogleAuth:ClientId"];
var googleClientSecret = builder.Configuration["GoogleAuth:ClientSecret"];
if (HasRealSecret(googleClientId) && HasRealSecret(googleClientSecret))
{
    authBuilder.AddGoogle(options =>
    {
        options.ClientId = googleClientId!;
        options.ClientSecret = googleClientSecret!;
        options.CallbackPath = builder.Configuration["GoogleAuth:CallbackPath"] ?? "/signin-google";
    });
}

var defaultConnectionString = ResolveDefaultConnectionString(builder.Configuration);

// Add database context
Microsoft.Extensions.DependencyInjection.EntityFrameworkServiceCollectionExtensions.AddDbContext<ApplicationDbContext>(
    builder.Services,
    options => options.UseSqlServer(defaultConnectionString,
        sqlOptions => sqlOptions.EnableRetryOnFailure(
            maxRetryCount: 3,
            maxRetryDelay: TimeSpan.FromSeconds(10),
            errorNumbersToAdd: null)));

// Add caching
builder.Services.AddMemoryCache();

// Add session support
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(30);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
});

// Register PayMongo payment service
builder.Services.AddHttpClient<IPayMongoService, PayMongoService>();

// Register email service
builder.Services.AddScoped<IEmailService, EmailService>();

// Register Google Books API service
builder.Services.AddHttpClient<IGoogleBooksService, GoogleBooksService>();
builder.Services.AddScoped<IBookService, BookService>();
builder.Services.AddScoped<IInventoryService, InventoryService>();

// Register Report services
builder.Services.AddScoped<BookEase.Services.InventoryReportService>();
builder.Services.AddScoped<BookEase.Services.AdminReportService>();

// Register Audit Log service
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<BookEase.Services.AuditLogService>();
builder.Services.AddScoped<BookEase.Services.ErpIntegrationService>();
builder.Services.AddScoped<BookEase.Services.ModuleAccessService>();

var app = builder.Build();

// Seed SuperAdmin account on startup
using (var scope = app.Services.CreateScope())
{
    var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("Startup");
    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

    try
    {
        // Fast connectivity probe so startup does not hang when remote DB is unreachable.
        var connStr = db.Database.GetConnectionString();
        if (string.IsNullOrWhiteSpace(connStr))
        {
            throw new InvalidOperationException("DefaultConnection is not configured.");
        }
        if (!db.Database.CanConnect())
        {
            throw new InvalidOperationException("Unable to connect to SQL Server using DefaultConnection.");
        }

        db.Database.Migrate();

        // Backfill missing Google metadata so deployed catalogs consistently include ISBN + descriptions.
        var googleBooksService = scope.ServiceProvider.GetRequiredService<IGoogleBooksService>();
        var booksNeedingMetadata = db.Books
            .Where(b => b.IsActive && (
                string.IsNullOrWhiteSpace(b.ISBN) ||
                string.IsNullOrWhiteSpace(b.Description) ||
                b.Description == "No description available."))
            .OrderByDescending(b => b.PublishedDate)
            .Take(200)
            .ToList();

        if (booksNeedingMetadata.Count > 0)
        {
            static string Limit(string value, int maxLength)
            {
                if (string.IsNullOrWhiteSpace(value))
                    return string.Empty;

                var trimmed = value.Trim();
                return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
            }

            static bool HasMeaningfulDescription(string? description)
            {
                if (string.IsNullOrWhiteSpace(description))
                    return false;

                return !string.Equals(description.Trim(), "No description available.", StringComparison.OrdinalIgnoreCase);
            }

            foreach (var book in booksNeedingMetadata)
            {
                var title = Limit(book.Title ?? string.Empty, 100);
                if (string.IsNullOrWhiteSpace(title))
                    continue;

                var author = Limit(book.Author ?? string.Empty, 100);
                var queries = new[]
                {
                    $"intitle:{title} inauthor:{author}",
                    $"intitle:{title}"
                };

                foreach (var query in queries)
                {
                    var candidates = await googleBooksService.SearchBooksAsync(query, 10);
                    var match = candidates.FirstOrDefault(c =>
                        !string.IsNullOrWhiteSpace(c.ISBN) &&
                        string.Equals((c.Title ?? string.Empty).Trim(), title, StringComparison.OrdinalIgnoreCase))
                        ?? candidates.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c.ISBN));

                    if (match == null)
                        continue;

                    if (string.IsNullOrWhiteSpace(book.ISBN))
                        book.ISBN = Limit(match.ISBN ?? string.Empty, 20);
                    if (!HasMeaningfulDescription(book.Description))
                        book.Description = Limit(match.Description ?? string.Empty, 500);
                    break;
                }

                if (string.IsNullOrWhiteSpace(book.Description))
                    book.Description = "No description available.";
            }

            db.SaveChanges();
        }

        if (!db.Users.Any(u => u.Role == "SuperAdmin"))
        {
            db.Users.Add(new BookEase.Models.User
            {
                FullName = "Super Admin",
                Email = "superadmin@bookease.com",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("SuperAdmin123!"),
                Role = "SuperAdmin",
                Status = "Active",
                CreatedAt = DateTime.UtcNow,
                IsFirstLogin = false
            });
            db.SaveChanges();
        }
    }
    catch (Exception ex)
    {
        logger.LogCritical(ex, "Database startup migration/seed failed. Application cannot run without database connectivity.");
        throw;
    }
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

// Handle forwarded headers from reverse proxy (MonsterASP / IIS)
app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
});

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

// Use session
app.UseSession();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
