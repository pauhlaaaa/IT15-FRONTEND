using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using BookEase.Data;
using BookEase.Filters;
using BookEase.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add<ForcePasswordChangeFilter>();
});

// Add cookie + Google authentication
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.AccessDeniedPath = "/Account/Login";
        options.ExpireTimeSpan = TimeSpan.FromMinutes(30);
        options.SlidingExpiration = true;
    })
    .AddGoogle(options =>
    {
        options.ClientId = builder.Configuration["GoogleAuth:ClientId"]!;
        options.ClientSecret = builder.Configuration["GoogleAuth:ClientSecret"]!;
        options.CallbackPath = "/signin-google";
    });

// Add database context
builder.Services.AddDbContext<BookEase.Data.ApplicationDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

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

// Register Report services
builder.Services.AddScoped<BookEase.Services.InventoryReportService>();
builder.Services.AddScoped<BookEase.Services.AdminReportService>();

// Register Audit Log service
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<BookEase.Services.AuditLogService>();

var app = builder.Build();

// Seed SuperAdmin account on startup
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    db.Database.Migrate();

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

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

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
