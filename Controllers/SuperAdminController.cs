using System.Text.Json;
using BookEase.Data;
using BookEase.Models;
using BookEase.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookEase.Controllers
{
    [Authorize(Roles = "SuperAdmin")]
    public class SuperAdminController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly IGoogleBooksService _googleBooks;
        private readonly AuditLogService _audit;

        public SuperAdminController(ApplicationDbContext context, IGoogleBooksService googleBooks, AuditLogService audit)
        {
            _context = context;
            _googleBooks = googleBooks;
            _audit = audit;
        }

        private int? GetUserId()
        {
            var s = User.FindFirst("UserId")?.Value;
            return int.TryParse(s, out var id) ? id : null;
        }

        // ── Dashboard ──
        [HttpGet]
        public async Task<IActionResult> Dashboard()
        {
            ViewData["Title"] = "Dashboard";
            ViewBag.TotalUsers = await _context.Users.CountAsync();
            ViewBag.TotalAdmins = await _context.Users.CountAsync(u => u.Role == "Admin");
            ViewBag.TotalStaff = await _context.Users.CountAsync(u => u.Role == "Staff");
            ViewBag.TotalCustomers = await _context.Users.CountAsync(u => u.Role == "Customer");
            ViewBag.TotalOrders = await _context.Orders.CountAsync();
            ViewBag.TotalRevenue = await _context.Payments.Where(p => p.PaymentStatus == "Paid").SumAsync(p => p.Amount);
            ViewBag.TotalBooks = await _context.Books.CountAsync();
            ViewBag.OpenTickets = await _context.SupportRequests.CountAsync(t => t.Status == "Open");
            ViewBag.PendingPayments = await _context.Payments.CountAsync(p => p.PaymentStatus == "Pending");
            ViewBag.CompletedOrders = await _context.Orders.CountAsync(o => o.ShippingStatus == "Delivered");
            ViewBag.ProcessingOrders = await _context.Orders.CountAsync(o => o.ShippingStatus == "Processing");
            ViewBag.CancelledOrders = await _context.Orders.CountAsync(o => o.ShippingStatus == "Cancelled");
            ViewBag.PendingOrders = await _context.Orders.CountAsync(o => o.ShippingStatus == "Pending");
            ViewBag.TicketsOpen = ViewBag.OpenTickets;
            ViewBag.TicketsInProgress = await _context.SupportRequests.CountAsync(t => t.Status == "In Progress");
            ViewBag.TicketsResolved = await _context.SupportRequests.CountAsync(t => t.Status == "Resolved");
            var now = DateTime.UtcNow;
            var monthlyData = new List<object>();
            for (var i = 11; i >= 0; i--)
            {
                var monthStart = new DateTime(now.Year, now.Month, 1).AddMonths(-i);
                var monthEnd = monthStart.AddMonths(1);
                var revenue = await _context.Payments
                    .Where(p => p.PaymentStatus == "Paid" && p.PaymentDate >= monthStart && p.PaymentDate < monthEnd)
                    .SumAsync(p => p.Amount);
                monthlyData.Add(new { label = monthStart.ToString("MMM", System.Globalization.CultureInfo.InvariantCulture), revenue });
            }
            ViewBag.MonthlySales = JsonSerializer.Serialize(monthlyData);
            return View();
        }

        // ══════════════════════════════════════════════
        //  USER & ROLE MANAGEMENT
        // ══════════════════════════════════════════════

        [HttpGet]
        public async Task<IActionResult> AdminAccounts()
        {
            ViewData["Title"] = "Admin Accounts";
            ViewBag.Admins = await _context.Users.Where(u => u.Role == "Admin").OrderByDescending(u => u.CreatedAt).ToListAsync();
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> StaffAccounts()
        {
            ViewData["Title"] = "Staff Accounts";
            ViewBag.Staff = await _context.Users.Where(u => u.Role == "Staff").OrderByDescending(u => u.CreatedAt).ToListAsync();
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> CustomerAccounts()
        {
            ViewData["Title"] = "Customer Accounts";
            ViewBag.Customers = await _context.Users.Where(u => u.Role == "Customer").OrderByDescending(u => u.CreatedAt).ToListAsync();
            return View();
        }

        [HttpGet]
        public IActionResult RoleManagement() { ViewData["Title"] = "Role Management"; return View(); }

        [HttpPost]
        public async Task<IActionResult> UpdateUserStatus(int userId, string status, string returnTo = "CustomerAccounts")
        {
            var user = await _context.Users.FindAsync(userId);
            if (user != null)
            {
                user.Status = status;
                await _context.SaveChangesAsync();
                await _audit.LogAsync("Update", "Users", $"Changed status of {user.Email} to {status}");
                TempData["SuccessMessage"] = $"User status updated to {status}.";
            }
            return RedirectToAction(returnTo);
        }

        [HttpPost]
        public async Task<IActionResult> DeleteUser(int userId, string returnTo = "CustomerAccounts")
        {
            var user = await _context.Users.FindAsync(userId);
            if (user != null && user.Role != "SuperAdmin")
            {
                var email = user.Email;
                _context.Users.Remove(user);
                await _context.SaveChangesAsync();
                await _audit.LogAsync("Delete", "Users", $"Deleted user: {email}");
                TempData["SuccessMessage"] = "User deleted successfully.";
            }
            return RedirectToAction(returnTo);
        }

        // ══════════════════════════════════════════════
        //  BOOK MANAGEMENT (Google API integration)
        // ══════════════════════════════════════════════

        [HttpGet]
        public async Task<IActionResult> Books()
        {
            ViewData["Title"] = "Book Management";
            ViewBag.Books = await _context.Books.OrderByDescending(b => b.Id).ToListAsync();
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> AddBook(string title, string author, string isbn, string description, decimal price, int stock, string category, string imageUrl)
        {
            var book = new Book
            {
                Title = title ?? "",
                Author = author ?? "",
                ISBN = isbn ?? "",
                Description = description ?? "",
                Price = price,
                Stock = stock,
                Category = category ?? "",
                ImageUrl = imageUrl ?? "",
                PublishedDate = DateTime.Now
            };
            _context.Books.Add(book);
            await _context.SaveChangesAsync();
            await _audit.LogAsync("Create", "Books", $"Added book: {title}");
            TempData["SuccessMessage"] = "Book added successfully!";
            return RedirectToAction("Books");
        }

        [HttpPost]
        public async Task<IActionResult> UpdateBook(int bookId, string title, string author, string isbn, string description, decimal price, int stock, string category, string imageUrl)
        {
            var book = await _context.Books.FindAsync(bookId);
            if (book != null)
            {
                book.Title = title ?? book.Title;
                book.Author = author ?? book.Author;
                book.ISBN = isbn ?? book.ISBN;
                book.Description = description ?? book.Description;
                book.Price = price;
                book.Stock = stock;
                book.Category = category ?? book.Category;
                if (!string.IsNullOrWhiteSpace(imageUrl)) book.ImageUrl = imageUrl;
                await _context.SaveChangesAsync();
                await _audit.LogAsync("Update", "Books", $"Updated book: {book.Title}");
                TempData["SuccessMessage"] = "Book updated successfully!";
            }
            return RedirectToAction("Books");
        }

        [HttpPost]
        public async Task<IActionResult> DeleteBook(int bookId)
        {
            var book = await _context.Books.FindAsync(bookId);
            if (book != null)
            {
                var bookTitle = book.Title;
                _context.Books.Remove(book);
                await _context.SaveChangesAsync();
                await _audit.LogAsync("Delete", "Books", $"Deleted book: {bookTitle}");
                TempData["SuccessMessage"] = "Book deleted successfully.";
            }
            return RedirectToAction("Books");
        }

        [HttpGet]
        public async Task<IActionResult> SearchGoogleBooks(string query)
        {
            if (string.IsNullOrWhiteSpace(query))
                return Json(new List<GoogleBookResult>());
            var results = await _googleBooks.SearchBooksAsync(query, 10);
            return Json(results);
        }

        [HttpPost]
        public async Task<IActionResult> ImportGoogleBook(string title, string author, string isbn, string description, decimal price, int stock, string category, string imageUrl)
        {
            var book = new Book
            {
                Title = title ?? "",
                Author = author ?? "",
                ISBN = isbn ?? "",
                Description = description ?? "",
                Price = price,
                Stock = stock > 0 ? stock : 10,
                Category = category ?? "General",
                ImageUrl = imageUrl ?? "",
                PublishedDate = DateTime.Now
            };
            _context.Books.Add(book);
            await _context.SaveChangesAsync();
            TempData["SuccessMessage"] = $"Book \"{book.Title}\" imported from Google Books!";
            return RedirectToAction("Books");
        }

        [HttpPost]
        public async Task<IActionResult> UploadBookImage(IFormFile file)
        {
            if (file == null || file.Length == 0)
                return Json(new { success = false, message = "No file uploaded." });
            var uploadsDir = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "uploads", "books");
            if (!Directory.Exists(uploadsDir)) Directory.CreateDirectory(uploadsDir);
            var fileName = $"{Guid.NewGuid()}{Path.GetExtension(file.FileName)}";
            var filePath = Path.Combine(uploadsDir, fileName);
            using (var stream = new FileStream(filePath, FileMode.Create))
                await file.CopyToAsync(stream);
            return Json(new { success = true, url = $"/uploads/books/{fileName}" });
        }

        // ══════════════════════════════════════════════
        //  ORDERS
        // ══════════════════════════════════════════════

        [HttpGet]
        public async Task<IActionResult> Orders()
        {
            ViewData["Title"] = "Orders Management";
            ViewBag.Orders = await _context.Orders.Include(o => o.User).Include(o => o.Items).ThenInclude(i => i.Book).Include(o => o.Payments).OrderByDescending(o => o.OrderDate).ToListAsync();
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> UpdateOrderStatus(int orderId, string paymentStatus, string shippingStatus)
        {
            var order = await _context.Orders.FindAsync(orderId);
            if (order != null)
            {
                if (!string.IsNullOrWhiteSpace(paymentStatus)) order.PaymentStatus = paymentStatus;
                if (!string.IsNullOrWhiteSpace(shippingStatus)) order.ShippingStatus = shippingStatus;
                await _context.SaveChangesAsync();
                await _audit.LogAsync("Update", "Orders", $"Updated order #{orderId}: Payment={paymentStatus}, Shipping={shippingStatus}");
                TempData["SuccessMessage"] = $"Order #{orderId} status updated.";
            }
            return RedirectToAction("Orders");
        }

        [HttpPost]
        public async Task<IActionResult> DeleteOrder(int orderId)
        {
            var order = await _context.Orders.Include(o => o.Items).Include(o => o.Payments).FirstOrDefaultAsync(o => o.Id == orderId);
            if (order != null)
            {
                _context.Orders.Remove(order);
                await _context.SaveChangesAsync();
                await _audit.LogAsync("Delete", "Orders", $"Deleted order #{orderId}");
                TempData["SuccessMessage"] = "Order deleted successfully.";
            }
            return RedirectToAction("Orders");
        }

        // ══════════════════════════════════════════════
        //  PAYMENTS
        // ══════════════════════════════════════════════

        [HttpGet]
        public async Task<IActionResult> Payments()
        {
            ViewData["Title"] = "Payments Management";
            var payments = await _context.Payments.Include(p => p.Order).ThenInclude(o => o!.User).OrderByDescending(p => p.PaymentDate).ToListAsync();
            ViewBag.Payments = payments;
            ViewBag.TotalPaid = payments.Where(p => p.PaymentStatus == "Paid").Sum(p => p.Amount);
            ViewBag.TotalPending = payments.Where(p => p.PaymentStatus == "Pending").Sum(p => p.Amount);
            ViewBag.TotalRefunded = payments.Where(p => p.PaymentStatus == "Refunded").Sum(p => p.Amount);
            ViewBag.TotalFailed = payments.Where(p => p.PaymentStatus == "Failed").Sum(p => p.Amount);
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> UpdatePaymentStatus(int paymentId, string status)
        {
            var payment = await _context.Payments.FindAsync(paymentId);
            if (payment != null)
            {
                payment.PaymentStatus = status;
                if (status == "Paid") payment.PaymentDate = DateTime.UtcNow;
                await _context.SaveChangesAsync();
                await _audit.LogAsync("Update", "Payments", $"Payment #{paymentId} marked as {status}");
                TempData["SuccessMessage"] = $"Payment #{paymentId} marked as {status}.";
            }
            return RedirectToAction("Payments");
        }

        // ══════════════════════════════════════════════
        //  INVOICES
        // ══════════════════════════════════════════════

        [HttpGet]
        public async Task<IActionResult> Invoices()
        {
            ViewData["Title"] = "Invoice Management";
            ViewBag.Invoices = await _context.Invoices.Include(i => i.Order).ThenInclude(o => o!.User).OrderByDescending(i => i.InvoiceDate).ToListAsync();
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> DeleteInvoice(int invoiceId)
        {
            var invoice = await _context.Invoices.FindAsync(invoiceId);
            if (invoice != null)
            {
                _context.Invoices.Remove(invoice);
                await _context.SaveChangesAsync();
                await _audit.LogAsync("Delete", "Invoices", $"Deleted invoice #{invoiceId}");
                TempData["SuccessMessage"] = "Invoice deleted.";
            }
            return RedirectToAction("Invoices");
        }

        // ══════════════════════════════════════════════
        //  SUPPORT TICKETS
        // ══════════════════════════════════════════════

        [HttpGet]
        public async Task<IActionResult> SupportTickets()
        {
            ViewData["Title"] = "Support Tickets";
            ViewBag.Tickets = await _context.SupportRequests.Include(t => t.User).Include(t => t.Order).Include(t => t.Replies).OrderByDescending(t => t.CreatedDate).ToListAsync();
            ViewBag.OpenCount = await _context.SupportRequests.CountAsync(t => t.Status == "Open");
            ViewBag.InProgressCount = await _context.SupportRequests.CountAsync(t => t.Status == "In Progress");
            ViewBag.ResolvedCount = await _context.SupportRequests.CountAsync(t => t.Status == "Resolved");
            ViewBag.ClosedCount = await _context.SupportRequests.CountAsync(t => t.Status == "Closed");
            ViewBag.StaffList = await _context.Users.Where(u => u.Role == "Staff" || u.Role == "Admin").Select(u => new { u.Id, u.FullName }).ToListAsync();
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> UpdateTicketStatus(int ticketId, string status)
        {
            var ticket = await _context.SupportRequests.FindAsync(ticketId);
            if (ticket != null)
            {
                ticket.Status = status;
                if (status == "Resolved") ticket.ResolvedDate = DateTime.UtcNow;
                await _context.SaveChangesAsync();
                await _audit.LogAsync("Update", "Support", $"Ticket #{ticketId} status changed to {status}");
                TempData["SuccessMessage"] = $"Ticket status updated to {status}.";
            }
            return RedirectToAction("SupportTickets");
        }

        [HttpPost]
        public async Task<IActionResult> UpdateTicketPriority(int ticketId, string priority)
        {
            var ticket = await _context.SupportRequests.FindAsync(ticketId);
            if (ticket != null)
            {
                ticket.Priority = priority;
                await _context.SaveChangesAsync();
                TempData["SuccessMessage"] = $"Ticket priority updated to {priority}.";
            }
            return RedirectToAction("SupportTickets");
        }

        [HttpPost]
        public async Task<IActionResult> ReplyToTicket(int ticketId, string message)
        {
            var ticket = await _context.SupportRequests.FindAsync(ticketId);
            if (ticket != null && !string.IsNullOrWhiteSpace(message))
            {
                var userId = GetUserId();
                var user = userId.HasValue ? await _context.Users.FindAsync(userId.Value) : null;
                var reply = new TicketReply
                {
                    TicketId = ticketId,
                    Author = user?.FullName ?? "Super Admin",
                    AuthorRole = "Admin",
                    Message = message,
                    CreatedDate = DateTime.UtcNow
                };
                _context.TicketReplies.Add(reply);
                if (ticket.Status == "Open") ticket.Status = "In Progress";
                await _context.SaveChangesAsync();
                TempData["SuccessMessage"] = "Reply sent successfully.";
            }
            return RedirectToAction("SupportTickets");
        }

        [HttpPost]
        public async Task<IActionResult> DeleteTicket(int ticketId)
        {
            var ticket = await _context.SupportRequests.Include(t => t.Replies).FirstOrDefaultAsync(t => t.Id == ticketId);
            if (ticket != null)
            {
                _context.SupportRequests.Remove(ticket);
                await _context.SaveChangesAsync();
                await _audit.LogAsync("Delete", "Support", $"Deleted ticket #{ticketId}");
                TempData["SuccessMessage"] = "Ticket deleted.";
            }
            return RedirectToAction("SupportTickets");
        }

        // ══════════════════════════════════════════════
        //  REPORTS
        // ══════════════════════════════════════════════

        [HttpGet]
        public IActionResult Reports() { ViewData["Title"] = "Reports & Analytics"; return View(); }

        // ══════════════════════════════════════════════
        //  SYSTEM CONFIGURATION
        // ══════════════════════════════════════════════

        [HttpGet]
        public IActionResult PaymentApiSettings() { ViewData["Title"] = "Payment API Settings"; return View(); }
        [HttpGet]
        public IActionResult SmtpSettings() { ViewData["Title"] = "SMTP Settings"; return View(); }
        [HttpGet]
        public IActionResult BooksApiSettings() { ViewData["Title"] = "Books API Settings"; return View(); }

        [HttpGet]
        public async Task<IActionResult> GeneralSettings()
        {
            ViewData["Title"] = "General Settings";
            var settings = await _context.SystemSettings.ToListAsync();
            ViewBag.WebsiteName = settings.FirstOrDefault(s => s.Key == "WebsiteName")?.Value ?? "BookEase";
            ViewBag.Tagline = settings.FirstOrDefault(s => s.Key == "Tagline")?.Value ?? "";
            ViewBag.Currency = settings.FirstOrDefault(s => s.Key == "Currency")?.Value ?? "PHP";
            ViewBag.TaxRate = settings.FirstOrDefault(s => s.Key == "TaxRate")?.Value ?? "12";
            ViewBag.DefaultOrderStatus = settings.FirstOrDefault(s => s.Key == "DefaultOrderStatus")?.Value ?? "Pending";
            ViewBag.MaintenanceMode = settings.FirstOrDefault(s => s.Key == "MaintenanceMode")?.Value ?? "false";
            ViewBag.SystemAnnouncement = settings.FirstOrDefault(s => s.Key == "SystemAnnouncement")?.Value ?? "";
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> SaveGeneralSettings(string websiteName, string tagline, string currency, string taxRate, string defaultOrderStatus, string maintenanceMode, string systemAnnouncement)
        {
            var kvPairs = new Dictionary<string, string>
            {
                ["WebsiteName"] = websiteName ?? "BookEase",
                ["Tagline"] = tagline ?? "",
                ["Currency"] = currency ?? "PHP",
                ["TaxRate"] = taxRate ?? "12",
                ["DefaultOrderStatus"] = defaultOrderStatus ?? "Pending",
                ["MaintenanceMode"] = maintenanceMode ?? "false",
                ["SystemAnnouncement"] = systemAnnouncement ?? ""
            };

            foreach (var kv in kvPairs)
            {
                var existing = await _context.SystemSettings.FirstOrDefaultAsync(s => s.Key == kv.Key);
                if (existing != null)
                {
                    existing.Value = kv.Value;
                    existing.UpdatedAt = DateTime.UtcNow;
                }
                else
                {
                    _context.SystemSettings.Add(new SystemSetting { Key = kv.Key, Value = kv.Value });
                }
            }
            await _context.SaveChangesAsync();
            await _audit.LogAsync("Update", "System", "Updated general settings");
            TempData["SuccessMessage"] = "Settings saved successfully!";
            return RedirectToAction("GeneralSettings");
        }

        [HttpGet]
        public async Task<IActionResult> AuditLogs()
        {
            ViewData["Title"] = "Audit Logs";
            var logs = await _context.AuditLogs
                .OrderByDescending(l => l.Timestamp)
                .ToListAsync();
            ViewBag.AuditLogs = logs;
            ViewBag.TotalLogs = logs.Count;
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> ExportAuditLogsPdf()
        {
            var logs = await _context.AuditLogs.OrderByDescending(l => l.Timestamp).ToListAsync();
            var stream = AuditLogReportHelper.GeneratePdf(logs);
            return File(stream, "application/pdf", $"AuditLogs_{DateTime.Now:yyyyMMdd}.pdf");
        }

        [HttpGet]
        public async Task<IActionResult> ExportAuditLogsExcel()
        {
            var logs = await _context.AuditLogs.OrderByDescending(l => l.Timestamp).ToListAsync();
            var stream = AuditLogReportHelper.GenerateExcel(logs);
            return File(stream, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"AuditLogs_{DateTime.Now:yyyyMMdd}.xlsx");
        }

        // ── Profile ──
        [HttpGet]
        public async Task<IActionResult> Profile()
        {
            ViewData["Title"] = "Profile Settings";
            var userId = GetUserId();
            if (userId.HasValue)
            {
                var user = await _context.Users.FindAsync(userId.Value);
                if (user != null)
                {
                    ViewBag.SAFirstName = user.FullName.Split(' ').FirstOrDefault() ?? "Super";
                    ViewBag.SALastName = user.FullName.Split(' ').Skip(1).FirstOrDefault() ?? "Admin";
                    ViewBag.SAEmail = user.Email;
                }
            }
            ViewBag.ProfileMsg = TempData["ProfileMsg"];
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> UpdateProfile(string firstName, string lastName)
        {
            var userId = GetUserId();
            if (userId.HasValue)
            {
                var user = await _context.Users.FindAsync(userId.Value);
                if (user != null)
                {
                    var fn = !string.IsNullOrWhiteSpace(firstName) ? firstName : "Super";
                    var ln = !string.IsNullOrWhiteSpace(lastName) ? lastName : "Admin";
                    user.FullName = $"{fn} {ln}".Trim();
                    await _context.SaveChangesAsync();
                }
            }
            TempData["ProfileMsg"] = "Profile updated successfully!";
            return RedirectToAction("Profile");
        }

        [HttpPost]
        public async Task<IActionResult> UpdatePassword(string currentPassword, string newPassword, string confirmPassword)
        {
            var userId = GetUserId();
            if (!userId.HasValue || string.IsNullOrWhiteSpace(newPassword) || newPassword != confirmPassword)
            {
                TempData["ProfileMsg"] = "Passwords do not match.";
                return RedirectToAction("Profile");
            }
            var user = await _context.Users.FindAsync(userId.Value);
            if (user != null && BCrypt.Net.BCrypt.Verify(currentPassword, user.PasswordHash))
            {
                user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(newPassword);
                await _context.SaveChangesAsync();
                TempData["ProfileMsg"] = "Password updated successfully!";
            }
            else { TempData["ProfileMsg"] = "Current password is incorrect."; }
            return RedirectToAction("Profile");
        }

        [HttpGet]
        public IActionResult UserManagement() => RedirectToAction("AdminAccounts");
        [HttpGet]
        public IActionResult SystemSettings() => RedirectToAction("GeneralSettings");
    }
}
