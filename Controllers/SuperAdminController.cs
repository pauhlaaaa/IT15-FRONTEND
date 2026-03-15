using BookEase.Data;
using BookEase.Models;
using BookEase.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Infrastructure;

namespace BookEase.Controllers
{
    [Authorize(Roles = "SuperAdmin")]
    public class SuperAdminController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly ModuleAccessService _moduleAccess;
        private readonly IWebHostEnvironment _environment;

        public SuperAdminController(ApplicationDbContext context, ModuleAccessService moduleAccess, IWebHostEnvironment environment)
        {
            _context = context;
            _moduleAccess = moduleAccess;
            _environment = environment;
        }

        private int? GetUserId()
        {
            var userIdStr = User.FindFirst("UserId")?.Value;
            if (int.TryParse(userIdStr, out var userId))
                return userId;

            var email = User.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value
                        ?? HttpContext.Session.GetString("UserEmail");
            if (!string.IsNullOrWhiteSpace(email))
            {
                var normalizedEmail = email.Trim().ToLower();
                var resolvedUserId = _context.Users
                    .AsNoTracking()
                    .Where(u => u.IsActive && u.Email.ToLower() == normalizedEmail)
                    .Select(u => (int?)u.Id)
                    .FirstOrDefault();
                if (resolvedUserId.HasValue)
                    return resolvedUserId.Value;
            }

            return null;
        }

        [HttpGet]
        public async Task<IActionResult> Dashboard()
        {
            ViewData["Title"] = "Dashboard";

            var totalUsers = await _context.Users.CountAsync(u => u.IsActive);
            var totalAdmins = await _context.Users.CountAsync(u => u.IsActive && u.Role == "Admin");
            var totalStaff = await _context.Users.CountAsync(u => u.IsActive && u.Role == "Staff");
            var totalCustomers = await _context.Users.CountAsync(u => u.IsActive && u.Role == "Customer");

            var last24Hours = DateTime.UtcNow.AddHours(-24);
            var failedLoginCount = await _context.AuditLogs.CountAsync(l =>
                l.Timestamp >= last24Hours &&
                l.Module == "Security" &&
                (l.Action == "Login Failed" || l.Action == "Failed Login"));

            var matrix = await _moduleAccess.GetMatrixAsync();
            var totalModules = ModuleAccessService.ModuleLabels.Count;
            var activeModules = matrix.Values
                .SelectMany(m => m)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Count();
            var disabledModules = Math.Max(0, totalModules - activeModules);

            var recentAuditLogs = await _context.AuditLogs
                .OrderByDescending(a => a.Timestamp)
                .Take(8)
                .ToListAsync();

            ViewBag.TotalUsers = totalUsers;
            ViewBag.TotalAdmins = totalAdmins;
            ViewBag.TotalStaff = totalStaff;
            ViewBag.TotalCustomers = totalCustomers;
            ViewBag.FailedLoginCount = failedLoginCount;
            ViewBag.ActiveModules = activeModules;
            ViewBag.TotalModules = totalModules;
            ViewBag.DisabledModules = disabledModules;
            ViewBag.RecentAuditLogs = recentAuditLogs;

            return View();
        }

        [HttpGet]
        public async Task<IActionResult> RoleManagement()
        {
            ViewData["Title"] = "Modules Management";
            var matrix = await _moduleAccess.GetMatrixAsync();

            ViewBag.ModuleLabels = ModuleAccessService.ModuleLabels;
            ViewBag.Matrix = matrix;
            ViewBag.UserCounts = await _context.Users
                .Where(u => u.IsActive)
                .GroupBy(u => u.Role)
                .ToDictionaryAsync(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);

            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveRoleModules(List<string> allKeys, List<string>? enabledKeys)
        {
            var roles = new[] { "Admin", "Staff", "Customer" };
            var result = roles.ToDictionary(r => r, _ => new HashSet<string>(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
            var enabledSet = new HashSet<string>(enabledKeys ?? new List<string>(), StringComparer.OrdinalIgnoreCase);

            foreach (var key in allKeys ?? new List<string>())
            {
                var parts = key.Split('|', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length != 2) continue;
                var role = parts[0];
                var module = parts[1];
                if (!result.ContainsKey(role)) continue;
                if (enabledSet.Contains(key))
                    result[role].Add(module);
            }

            await _moduleAccess.SaveMatrixAsync(result);
            TempData["SuccessMessage"] = "Module access saved successfully.";
            return RedirectToAction(nameof(RoleManagement));
        }

        [HttpGet]
        public async Task<IActionResult> AuditLogs()
        {
            ViewData["Title"] = "Audit Logs";
            var logs = await _context.AuditLogs
                .OrderByDescending(a => a.Timestamp)
                .Take(500)
                .ToListAsync();
            ViewBag.AuditLogs = logs;
            ViewBag.TotalLogs = logs.Count;
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> ExportAuditLogsPdf(DateTime? from = null, DateTime? to = null)
        {
            var logsQuery = _context.AuditLogs.AsNoTracking().AsQueryable();

            if (from.HasValue)
                logsQuery = logsQuery.Where(l => l.Timestamp >= from.Value.Date);
            if (to.HasValue)
            {
                var endExclusive = to.Value.Date.AddDays(1);
                logsQuery = logsQuery.Where(l => l.Timestamp < endExclusive);
            }

            var logs = await logsQuery
                .OrderByDescending(l => l.Timestamp)
                .ToListAsync();

            QuestPDF.Settings.License = LicenseType.Community;
            var stream = AuditLogReportHelper.GeneratePdf(logs, _environment.WebRootPath);
            return File(stream.ToArray(), "application/pdf", $"BookEase_Audit_Logs_{DateTime.Now:yyyyMMdd}.pdf");
        }

        [HttpGet]
        public async Task<IActionResult> ExportAuditLogsExcel(DateTime? from = null, DateTime? to = null)
        {
            var logsQuery = _context.AuditLogs.AsNoTracking().AsQueryable();

            if (from.HasValue)
                logsQuery = logsQuery.Where(l => l.Timestamp >= from.Value.Date);
            if (to.HasValue)
            {
                var endExclusive = to.Value.Date.AddDays(1);
                logsQuery = logsQuery.Where(l => l.Timestamp < endExclusive);
            }

            var logs = await logsQuery
                .OrderByDescending(l => l.Timestamp)
                .ToListAsync();

            var stream = AuditLogReportHelper.GenerateExcel(logs);
            return File(stream.ToArray(),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"BookEase_Audit_Logs_{DateTime.Now:yyyyMMdd}.xlsx");
        }

        [HttpGet]
        public async Task<IActionResult> AdminAccounts()
        {
            ViewBag.Admins = await _context.Users.Where(u => u.Role == "Admin").OrderByDescending(u => u.CreatedAt).ToListAsync();
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> StaffAccounts()
        {
            ViewBag.Staff = await _context.Users.Where(u => u.Role == "Staff").OrderByDescending(u => u.CreatedAt).ToListAsync();
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> CustomerAccounts()
        {
            ViewBag.Customers = await _context.Users.Where(u => u.Role == "Customer").OrderByDescending(u => u.CreatedAt).ToListAsync();
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> Profile()
        {
            var userId = GetUserId();
            var user = userId.HasValue
                ? await _context.Users.FirstOrDefaultAsync(u => u.Id == userId.Value)
                : null;

            var fullName = user?.FullName?.Trim() ?? "Super Admin";
            var nameParts = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            ViewBag.SAFirstName = nameParts.Length > 0 ? nameParts[0] : "Super";
            ViewBag.SALastName = nameParts.Length > 1 ? string.Join(" ", nameParts.Skip(1)) : "Admin";
            ViewBag.SAEmail = user?.Email ?? (User.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value ?? "superadmin@bookease.com");
            ViewBag.ProfileMsg = TempData["ProfileMsg"] as string;
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateProfile(string firstName, string lastName)
        {
            var userId = GetUserId();
            if (!userId.HasValue) return RedirectToAction(nameof(Profile));

            var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == userId.Value);
            if (user == null) return RedirectToAction(nameof(Profile));

            var full = $"{firstName} {lastName}".Trim();
            if (!string.IsNullOrWhiteSpace(full))
            {
                user.FullName = full;
                await _context.SaveChangesAsync();
                TempData["ProfileMsg"] = "Profile updated successfully.";
            }
            return RedirectToAction(nameof(Profile));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdatePassword(string currentPassword, string newPassword, string confirmPassword)
        {
            if (string.IsNullOrWhiteSpace(newPassword) || newPassword != confirmPassword)
            {
                TempData["ProfileMsg"] = "Password update failed. Please check your inputs.";
                return RedirectToAction(nameof(Profile));
            }

            var userId = GetUserId();
            if (!userId.HasValue) return RedirectToAction(nameof(Profile));

            var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == userId.Value);
            if (user == null) return RedirectToAction(nameof(Profile));

            if (!string.IsNullOrWhiteSpace(currentPassword) && !BCrypt.Net.BCrypt.Verify(currentPassword, user.PasswordHash))
            {
                TempData["ProfileMsg"] = "Current password is incorrect.";
                return RedirectToAction(nameof(Profile));
            }

            user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(newPassword);
            await _context.SaveChangesAsync();
            TempData["ProfileMsg"] = "Password updated successfully.";
            return RedirectToAction(nameof(Profile));
        }

        [HttpGet]
        public IActionResult RestoreCenter() => View();

        [HttpGet]
        public async Task<IActionResult> ArchivedAdmins()
        {
            ViewBag.Admins = await _context.Users.Where(u => u.Role == "Admin" && !u.IsActive).OrderByDescending(u => u.CreatedAt).ToListAsync();
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> ArchivedStaff()
        {
            ViewBag.Staff = await _context.Users.Where(u => u.Role == "Staff" && !u.IsActive).OrderByDescending(u => u.CreatedAt).ToListAsync();
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> ArchivedCustomers()
        {
            ViewBag.Customers = await _context.Users.Where(u => u.Role == "Customer" && !u.IsActive).OrderByDescending(u => u.CreatedAt).ToListAsync();
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> ArchivedBooks()
        {
            ViewBag.Books = await _context.Books.Where(b => !b.IsActive).OrderByDescending(b => b.Id).ToListAsync();
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> ArchivedOrders()
        {
            ViewBag.Orders = await _context.Orders.Include(o => o.User).Where(o => !o.IsActive).OrderByDescending(o => o.OrderDate).ToListAsync();
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RestoreUser(int id)
        {
            var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == id);
            if (user != null)
            {
                user.IsActive = true;
                user.Status = "Active";
                await _context.SaveChangesAsync();
            }
            return RedirectToAction(nameof(RestoreCenter));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RestoreBook(int id)
        {
            var book = await _context.Books.FirstOrDefaultAsync(b => b.Id == id);
            if (book != null)
            {
                book.IsActive = true;
                await _context.SaveChangesAsync();
            }
            return RedirectToAction(nameof(RestoreCenter));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RestoreOrder(int id)
        {
            var order = await _context.Orders.FirstOrDefaultAsync(o => o.Id == id);
            if (order != null)
            {
                order.IsActive = true;
                await _context.SaveChangesAsync();
            }
            return RedirectToAction(nameof(RestoreCenter));
        }

        [HttpGet]
        public async Task<IActionResult> Orders()
        {
            ViewBag.Orders = await _context.Orders.Include(o => o.User).OrderByDescending(o => o.OrderDate).ToListAsync();
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> Books()
        {
            ViewBag.Books = await _context.Books.OrderByDescending(b => b.Id).ToListAsync();
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> Invoices()
        {
            ViewBag.Invoices = await _context.Invoices.Include(i => i.Order).OrderByDescending(i => i.InvoiceDate).ToListAsync();
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> Payments()
        {
            var payments = await _context.Payments.Include(p => p.Order).OrderByDescending(p => p.PaymentDate).ToListAsync();
            ViewBag.Payments = payments;
            ViewBag.TotalPaid = payments.Where(p => p.PaymentStatus == "Paid").Sum(p => p.Amount);
            ViewBag.TotalPending = payments.Where(p => p.PaymentStatus == "Pending").Sum(p => p.Amount);
            ViewBag.TotalRefunded = payments.Where(p => p.PaymentStatus == "Refunded").Sum(p => p.Amount);
            ViewBag.TotalFailed = payments.Where(p => p.PaymentStatus == "Failed").Sum(p => p.Amount);
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> SupportTickets()
        {
            var tickets = await _context.SupportRequests
                .Include(t => t.User)
                .Include(t => t.Order)
                .OrderByDescending(t => t.CreatedDate)
                .ToListAsync();

            ViewBag.Tickets = tickets;
            ViewBag.OpenCount = tickets.Count(t => t.Status == "Pending");
            ViewBag.InProgressCount = tickets.Count(t => t.Status == "Replied");
            ViewBag.ResolvedCount = tickets.Count(t => t.Status == "Closed");
            ViewBag.ClosedCount = tickets.Count(t => t.Status == "Closed");
            return View();
        }

        [HttpGet]
        public IActionResult Reports() => View();

        [HttpGet]
        public IActionResult GeneralSettings()
        {
            ViewBag.WebsiteName = GetSetting("WebsiteName", "BookEase");
            ViewBag.Tagline = GetSetting("Tagline", "Your trusted online bookstore");
            ViewBag.Currency = GetSetting("Currency", "PHP");
            ViewBag.TaxRate = GetSetting("TaxRate", "0");
            ViewBag.DefaultOrderStatus = GetSetting("DefaultOrderStatus", "Pending");
            ViewBag.MaintenanceMode = GetSetting("MaintenanceMode", "false");
            ViewBag.SystemAnnouncement = GetSetting("SystemAnnouncement", "");
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveGeneralSettings()
        {
            foreach (var key in Request.Form.Keys)
            {
                await UpsertSettingAsync(key, Request.Form[key].ToString());
            }
            TempData["SuccessMessage"] = "Settings saved.";
            return RedirectToAction(nameof(GeneralSettings));
        }

        [HttpGet]
        public IActionResult PaymentApiSettings() => View();

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> PaymentApiSettings(IFormCollection form)
        {
            foreach (var key in form.Keys)
            {
                await UpsertSettingAsync($"PaymentApi:{key}", form[key].ToString());
            }
            TempData["SuccessMessage"] = "Payment API settings saved.";
            return RedirectToAction(nameof(PaymentApiSettings));
        }

        [HttpGet]
        public IActionResult BooksApiSettings() => View();

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> BooksApiSettings(IFormCollection form)
        {
            foreach (var key in form.Keys)
            {
                await UpsertSettingAsync($"BooksApi:{key}", form[key].ToString());
            }
            TempData["SuccessMessage"] = "Books API settings saved.";
            return RedirectToAction(nameof(BooksApiSettings));
        }

        [HttpGet]
        public IActionResult SmtpSettings() => View();

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SmtpSettings(IFormCollection form)
        {
            foreach (var key in form.Keys)
            {
                await UpsertSettingAsync($"Smtp:{key}", form[key].ToString());
            }
            TempData["SuccessMessage"] = "SMTP settings saved.";
            return RedirectToAction(nameof(SmtpSettings));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateUserStatus(int userId, string? status)
        {
            var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == userId);
            if (user != null)
            {
                user.Status = string.IsNullOrWhiteSpace(status)
                    ? (user.IsActive ? "Inactive" : "Active")
                    : status;
                user.IsActive = string.Equals(user.Status, "Active", StringComparison.OrdinalIgnoreCase);
                await _context.SaveChangesAsync();
            }
            return Redirect(Request.Headers["Referer"].ToString());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteUser(int userId)
        {
            var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == userId);
            if (user != null)
            {
                user.IsActive = false;
                user.Status = "Inactive";
                await _context.SaveChangesAsync();
            }
            return Redirect(Request.Headers["Referer"].ToString());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdatePaymentStatus(int paymentId, string paymentStatus)
        {
            var payment = await _context.Payments.FirstOrDefaultAsync(p => p.Id == paymentId);
            if (payment != null && !string.IsNullOrWhiteSpace(paymentStatus))
            {
                payment.PaymentStatus = paymentStatus;
                await _context.SaveChangesAsync();
            }
            return Redirect(Request.Headers["Referer"].ToString());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateTicketStatus(int ticketId, string status)
        {
            var ticket = await _context.SupportRequests.FirstOrDefaultAsync(t => t.Id == ticketId);
            if (ticket != null && !string.IsNullOrWhiteSpace(status))
            {
                ticket.Status = status;
                if (string.Equals(status, "Closed", StringComparison.OrdinalIgnoreCase))
                    ticket.ResolvedDate = DateTime.UtcNow;
                await _context.SaveChangesAsync();
            }
            return Redirect(Request.Headers["Referer"].ToString());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateTicketPriority(int ticketId, string priority)
        {
            var ticket = await _context.SupportRequests.FirstOrDefaultAsync(t => t.Id == ticketId);
            if (ticket != null && !string.IsNullOrWhiteSpace(priority))
            {
                ticket.Priority = priority;
                await _context.SaveChangesAsync();
            }
            return Redirect(Request.Headers["Referer"].ToString());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ReplyToTicket(int ticketId, string replyMessage)
        {
            if (!string.IsNullOrWhiteSpace(replyMessage))
            {
                _context.TicketReplies.Add(new TicketReply
                {
                    TicketId = ticketId,
                    Author = "Super Admin",
                    AuthorRole = "Admin",
                    Message = replyMessage.Trim(),
                    CreatedDate = DateTime.UtcNow
                });
                await _context.SaveChangesAsync();
            }
            return Redirect(Request.Headers["Referer"].ToString());
        }

        private string GetSetting(string key, string defaultValue = "")
        {
            return _context.SystemSettings
                .AsNoTracking()
                .FirstOrDefault(s => s.Key == key)?.Value ?? defaultValue;
        }

        private async Task UpsertSettingAsync(string key, string value)
        {
            var setting = await _context.SystemSettings.FirstOrDefaultAsync(s => s.Key == key);
            if (setting == null)
            {
                _context.SystemSettings.Add(new SystemSetting
                {
                    Key = key,
                    Value = value ?? string.Empty,
                    UpdatedAt = DateTime.UtcNow
                });
            }
            else
            {
                setting.Value = value ?? string.Empty;
                setting.UpdatedAt = DateTime.UtcNow;
            }

            await _context.SaveChangesAsync();
        }
    }
}
