using BookEase.Data;
using BookEase.Models;
using BookEase.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookEase.Controllers
{
    [Authorize(Roles = "Admin,SuperAdmin")]
    public class AdminController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly InventoryReportService _inventoryReport;
        private readonly AdminReportService _adminReport;
        private readonly AuditLogService _audit;

        public AdminController(ApplicationDbContext context, InventoryReportService inventoryReport, AdminReportService adminReport, AuditLogService audit)
        {
            _context = context;
            _inventoryReport = inventoryReport;
            _adminReport = adminReport;
            _audit = audit;
        }

        private int? GetUserId()
        {
            var s = User.FindFirst("UserId")?.Value;
            return int.TryParse(s, out var id) ? id : null;
        }

        // ───── Notification API ─────
        [HttpGet]
        public async Task<IActionResult> GetNotifications()
        {
            var pendingOrders = await _context.Orders.CountAsync(o => o.ShippingStatus == "Pending");
            var processingOrders = await _context.Orders.CountAsync(o => o.ShippingStatus == "Processing");
            var openTickets = await _context.SupportRequests.CountAsync(t => t.Status == "Open");
            var newCustomers = await _context.Users.CountAsync(u => u.Role == "Customer" && u.CreatedAt >= DateTime.UtcNow.AddDays(-7));

            var notifications = new List<object>();

            if (pendingOrders > 0)
                notifications.Add(new { icon = "order", message = $"{pendingOrders} pending order(s) awaiting review", type = "warning", link = "/Admin/Orders" });
            if (processingOrders > 0)
                notifications.Add(new { icon = "order", message = $"{processingOrders} order(s) being processed", type = "info", link = "/Admin/Orders" });
            if (openTickets > 0)
                notifications.Add(new { icon = "ticket", message = $"{openTickets} open support ticket(s)", type = "danger", link = "/Admin/Support" });
            if (newCustomers > 0)
                notifications.Add(new { icon = "user", message = $"{newCustomers} new customer(s) this week", type = "success", link = "/Admin/Customers" });

            var totalCount = pendingOrders + openTickets;

            return Json(new { count = totalCount, notifications });
        }

        // ───── Dashboard ─────
        [HttpGet]
        public async Task<IActionResult> Dashboard()
        {
            ViewData["Title"] = "Admin Dashboard";
            ViewBag.TotalOrders = await _context.Orders.CountAsync();
            ViewBag.TotalCustomers = await _context.Users.CountAsync(u => u.Role == "Customer");
            ViewBag.TotalBooks = await _context.Books.CountAsync();
            ViewBag.TotalRevenue = await _context.Payments.Where(p => p.PaymentStatus == "Paid").SumAsync(p => p.Amount);
            ViewBag.PendingOrders = await _context.Orders.CountAsync(o => o.ShippingStatus == "Pending" || o.ShippingStatus == "Processing");
            ViewBag.OpenTickets = await _context.SupportRequests.CountAsync(t => t.Status == "Open");
            return View();
        }

        // ───── Customer Management ─────
        [HttpGet]
        public async Task<IActionResult> Customers()
        {
            ViewData["Title"] = "Customer Management";
            ViewBag.Customers = await _context.Users.Where(u => u.Role == "Customer").OrderByDescending(u => u.CreatedAt).ToListAsync();
            ViewBag.CustMsg = TempData["CustMsg"];
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleCustomerStatus(int customerId)
        {
            var user = await _context.Users.FindAsync(customerId);
            if (user != null && user.Role == "Customer")
            {
                user.Status = user.Status == "Active" ? "Inactive" : "Active";
                await _context.SaveChangesAsync();
                TempData["CustMsg"] = $"Customer \"{user.FullName}\" status set to {user.Status}.";
            }
            return RedirectToAction("Customers");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteCustomer(int customerId)
        {
            var user = await _context.Users.FindAsync(customerId);
            if (user != null && user.Role == "Customer")
            {
                var name = user.FullName;
                _context.Users.Remove(user);
                await _context.SaveChangesAsync();
                await _audit.LogAsync("Delete", "Users", $"Deleted customer: {name}");
                TempData["CustMsg"] = $"Customer \"{name}\" has been deleted.";
            }
            return RedirectToAction("Customers");
        }

        // ───── Book Management (CRUD) ─────
        [HttpGet]
        public async Task<IActionResult> Books()
        {
            ViewData["Title"] = "Book Management";
            ViewBag.Books = await _context.Books.OrderBy(b => b.Id).ToListAsync();
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> AddBook(string title, string author, string isbn, string? description, decimal price, int stock, string? imageUrl, string? category)
        {
            if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(author))
            {
                TempData["BookMsg"] = "Title and Author are required.";
                return RedirectToAction("Books");
            }

            var book = new Book
            {
                Title = title.Trim(),
                Author = author.Trim(),
                ISBN = isbn?.Trim() ?? "",
                Description = description?.Trim() ?? "",
                Price = price,
                Stock = stock,
                ImageUrl = imageUrl?.Trim() ?? "",
                Category = category?.Trim() ?? "General",
                PublishedDate = DateTime.UtcNow
            };

            _context.Books.Add(book);
            await _context.SaveChangesAsync();
            await _audit.LogAsync("Create", "Books", $"Added book: {title}");
            TempData["BookMsg"] = $"\"{title}\" added to catalog successfully!";
            return RedirectToAction("Books");
        }

        [HttpPost]
        public async Task<IActionResult> EditBook(int bookId, string title, string author, string isbn, string? description, decimal price, int stock, string? imageUrl, string? category)
        {
            var book = await _context.Books.FindAsync(bookId);
            if (book == null) return RedirectToAction("Books");

            book.Title = title?.Trim() ?? book.Title;
            book.Author = author?.Trim() ?? book.Author;
            book.ISBN = isbn?.Trim() ?? book.ISBN;
            if (description != null) book.Description = description.Trim();
            book.Price = price;
            book.Stock = stock;
            if (imageUrl != null) book.ImageUrl = imageUrl.Trim();
            if (!string.IsNullOrWhiteSpace(category)) book.Category = category.Trim();

            await _context.SaveChangesAsync();
            await _audit.LogAsync("Update", "Books", $"Updated book: {book.Title}");
            TempData["BookMsg"] = $"\"{book.Title}\" updated successfully!";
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
                TempData["BookMsg"] = $"\"{bookTitle}\" deleted from catalog.";
            }
            return RedirectToAction("Books");
        }

        [HttpPost]
        public async Task<IActionResult> UpdateBookStock(int bookId, int stock)
        {
            var book = await _context.Books.FindAsync(bookId);
            if (book != null)
            {
                book.Stock = stock;
                await _context.SaveChangesAsync();
                TempData["BookMsg"] = $"Stock for \"{book.Title}\" updated to {stock}.";
            }
            return RedirectToAction("Books");
        }

        // ───── Orders Management ─────
        [HttpGet]
        public async Task<IActionResult> Orders()
        {
            ViewData["Title"] = "Orders Management";
            ViewBag.Orders = await _context.Orders
                .Include(o => o.User)
                .Include(o => o.Items)
                .Include(o => o.Payments)
                .OrderByDescending(o => o.OrderDate)
                .ToListAsync();

            ViewBag.TotalOrders = await _context.Orders.CountAsync();
            ViewBag.PendingOrders = await _context.Orders.CountAsync(o => o.ShippingStatus == "Pending");
            ViewBag.ProcessingOrders = await _context.Orders.CountAsync(o => o.ShippingStatus == "Processing");
            ViewBag.ShippedOrders = await _context.Orders.CountAsync(o => o.ShippingStatus == "Shipped");
            ViewBag.DeliveredOrders = await _context.Orders.CountAsync(o => o.ShippingStatus == "Delivered");
            ViewBag.CancelledOrders = await _context.Orders.CountAsync(o => o.ShippingStatus == "Cancelled");
            ViewBag.TotalRevenue = await _context.Payments.Where(p => p.PaymentStatus == "Paid").SumAsync(p => p.Amount);

            return View();
        }

        [HttpPost]
        public async Task<IActionResult> UpdateOrderStatus(int orderId, string? paymentStatus, string? shippingStatus)
        {
            var order = await _context.Orders.FindAsync(orderId);
            if (order != null)
            {
                if (!string.IsNullOrWhiteSpace(paymentStatus)) order.PaymentStatus = paymentStatus;
                if (!string.IsNullOrWhiteSpace(shippingStatus)) order.ShippingStatus = shippingStatus;
                await _context.SaveChangesAsync();
                TempData["OrderMsg"] = $"Order #{order.OrderNumber} status updated.";
            }
            return RedirectToAction("Orders");
        }

        [HttpPost]
        public async Task<IActionResult> CancelOrder(int orderId)
        {
            var order = await _context.Orders.FindAsync(orderId);
            if (order != null)
            {
                order.ShippingStatus = "Cancelled";
                order.PaymentStatus = order.PaymentStatus == "Paid" ? "Refunded" : "Failed";
                await _context.SaveChangesAsync();
                TempData["OrderMsg"] = $"Order #{order.OrderNumber} has been cancelled.";
            }
            return RedirectToAction("Orders");
        }

        // ───── Payments ─────
        [HttpGet]
        public async Task<IActionResult> Payments()
        {
            ViewData["Title"] = "Payments Management";
            ViewBag.Payments = await _context.Payments.Include(p => p.Order).ThenInclude(o => o!.User).OrderByDescending(p => p.PaymentDate).ToListAsync();
            ViewBag.TotalPaid = await _context.Payments.Where(p => p.PaymentStatus == "Paid").SumAsync(p => p.Amount);
            ViewBag.TotalPending = await _context.Payments.Where(p => p.PaymentStatus == "Pending").SumAsync(p => p.Amount);
            ViewBag.TotalRefunded = await _context.Payments.Where(p => p.PaymentStatus == "Refunded").SumAsync(p => p.Amount);
            ViewBag.TotalFailed = await _context.Payments.Where(p => p.PaymentStatus == "Failed").SumAsync(p => p.Amount);
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> UpdatePaymentStatus(int paymentId, string status)
        {
            var payment = await _context.Payments.FindAsync(paymentId);
            if (payment != null)
            {
                payment.PaymentStatus = status;
                await _context.SaveChangesAsync();
                TempData["PayMsg"] = $"Payment #{payment.Id} marked as {status}.";
            }
            return RedirectToAction("Payments");
        }

        // ───── Invoices ─────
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
            if (invoice != null) { _context.Invoices.Remove(invoice); await _context.SaveChangesAsync(); TempData["InvMsg"] = "Invoice deleted."; }
            return RedirectToAction("Invoices");
        }

        // ───── Support ─────
        [HttpGet]
        public async Task<IActionResult> Support()
        {
            ViewData["Title"] = "Support Monitoring";
            ViewBag.Tickets = await _context.SupportRequests.Include(t => t.User).OrderByDescending(t => t.CreatedDate).ToListAsync();
            ViewBag.OpenCount = await _context.SupportRequests.CountAsync(t => t.Status == "Open");
            ViewBag.InProgressCount = await _context.SupportRequests.CountAsync(t => t.Status == "In Progress");
            ViewBag.ResolvedCount = await _context.SupportRequests.CountAsync(t => t.Status == "Resolved");
            ViewBag.ClosedCount = await _context.SupportRequests.CountAsync(t => t.Status == "Closed");
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> UpdateTicketStatus(int ticketId, string status)
        {
            var ticket = await _context.SupportRequests.FindAsync(ticketId);
            if (ticket != null)
            {
                ticket.Status = status;
                if (status == "Resolved" || status == "Closed") ticket.ResolvedDate = DateTime.UtcNow;
                await _context.SaveChangesAsync();
                TempData["TicketMsg"] = $"Ticket #{ticket.TicketNumber} status changed to {status}.";
            }
            return RedirectToAction("Support");
        }

        [HttpPost]
        public async Task<IActionResult> UpdateTicketPriority(int ticketId, string priority)
        {
            var ticket = await _context.SupportRequests.FindAsync(ticketId);
            if (ticket != null)
            {
                ticket.Priority = priority;
                await _context.SaveChangesAsync();
                TempData["TicketMsg"] = $"Ticket #{ticket.TicketNumber} priority changed to {priority}.";
            }
            return RedirectToAction("Support");
        }

        [HttpPost]
        public async Task<IActionResult> DeleteTicket(int ticketId)
        {
            var ticket = await _context.SupportRequests.Include(t => t.Replies).FirstOrDefaultAsync(t => t.Id == ticketId);
            if (ticket != null) { _context.SupportRequests.Remove(ticket); await _context.SaveChangesAsync(); TempData["TicketMsg"] = "Ticket deleted."; }
            return RedirectToAction("Support");
        }

        // ───── Image Upload ─────
        [HttpPost]
        public async Task<IActionResult> UploadBookImage(IFormFile file)
        {
            if (file == null || file.Length == 0)
                return Json(new { success = false, message = "No file selected." });

            var uploads = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "uploads", "books");
            Directory.CreateDirectory(uploads);

            var fileName = $"{Guid.NewGuid()}{Path.GetExtension(file.FileName)}";
            var filePath = Path.Combine(uploads, fileName);

            using (var stream = new FileStream(filePath, FileMode.Create))
            {
                await file.CopyToAsync(stream);
            }

            return Json(new { success = true, url = $"/uploads/books/{fileName}" });
        }

        // ───── Reports ─────
        [HttpGet]
        public async Task<IActionResult> Reports()
        {
            ViewData["Title"] = "Reports";

            // Sales data for the report
            var now = DateTime.UtcNow;

            // Daily sales (today)
            var todayStart = now.Date;
            var dailyOrders = await _context.Orders
                .Where(o => o.OrderDate >= todayStart && o.PaymentStatus == "Paid")
                .Include(o => o.Items)
                .ToListAsync();
            ViewBag.DailyRevenue = dailyOrders.Sum(o => o.TotalAmount);
            ViewBag.DailyTopBooks = dailyOrders
                .SelectMany(o => o.Items ?? new())
                .GroupBy(i => i.BookTitle)
                .Select(g => new { Title = g.Key, Qty = g.Sum(x => x.Quantity) })
                .OrderByDescending(x => x.Qty)
                .Take(5)
                .ToList();

            // Monthly sales (this month)
            var monthStart = new DateTime(now.Year, now.Month, 1);
            var monthlyOrders = await _context.Orders
                .Where(o => o.OrderDate >= monthStart && o.PaymentStatus == "Paid")
                .Include(o => o.Items)
                .ToListAsync();
            ViewBag.MonthlyRevenue = monthlyOrders.Sum(o => o.TotalAmount);
            ViewBag.MonthlyTopBooks = monthlyOrders
                .SelectMany(o => o.Items ?? new())
                .GroupBy(i => i.BookTitle)
                .Select(g => new { Title = g.Key, Qty = g.Sum(x => x.Quantity) })
                .OrderByDescending(x => x.Qty)
                .Take(5)
                .ToList();

            // Yearly sales (this year)
            var yearStart = new DateTime(now.Year, 1, 1);
            var yearlyOrders = await _context.Orders
                .Where(o => o.OrderDate >= yearStart && o.PaymentStatus == "Paid")
                .Include(o => o.Items)
                .ToListAsync();
            ViewBag.YearlyRevenue = yearlyOrders.Sum(o => o.TotalAmount);
            ViewBag.YearlyTopBooks = yearlyOrders
                .SelectMany(o => o.Items ?? new())
                .GroupBy(i => i.BookTitle)
                .Select(g => new { Title = g.Key, Qty = g.Sum(x => x.Quantity) })
                .OrderByDescending(x => x.Qty)
                .Take(5)
                .ToList();

            // Order stats
            ViewBag.TotalOrderCount = await _context.Orders.CountAsync();
            ViewBag.CompletedOrders = await _context.Orders.CountAsync(o => o.ShippingStatus == "Delivered");
            ViewBag.CancelledOrders = await _context.Orders.CountAsync(o => o.ShippingStatus == "Cancelled");
            ViewBag.ProcessingOrders = await _context.Orders.CountAsync(o => o.ShippingStatus == "Processing" || o.ShippingStatus == "Pending" || o.ShippingStatus == "Shipped");

            // Payment stats
            ViewBag.PaidTotal = await _context.Payments.Where(p => p.PaymentStatus == "Paid").SumAsync(p => p.Amount);
            ViewBag.PendingTotal = await _context.Payments.Where(p => p.PaymentStatus == "Pending").SumAsync(p => p.Amount);
            ViewBag.RefundTotal = await _context.Payments.Where(p => p.PaymentStatus == "Refunded").SumAsync(p => p.Amount);

            // Customer stats
            ViewBag.NewCustomersMonth = await _context.Users.CountAsync(u => u.Role == "Customer" && u.CreatedAt >= monthStart);
            ViewBag.ActiveCustomers = await _context.Users.CountAsync(u => u.Role == "Customer" && u.Status == "Active");
            ViewBag.InactiveCustomers = await _context.Users.CountAsync(u => u.Role == "Customer" && u.Status != "Active");

            // Support stats
            ViewBag.OpenTickets = await _context.SupportRequests.CountAsync(t => t.Status == "Open");
            ViewBag.InProgressTickets = await _context.SupportRequests.CountAsync(t => t.Status == "In Progress");
            ViewBag.ResolvedTickets = await _context.SupportRequests.CountAsync(t => t.Status == "Resolved" || t.Status == "Closed");

            return View();
        }

        // ───── Export: Orders ─────
        [HttpGet]
        public async Task<IActionResult> ExportOrdersPdf()
        {
            var orders = await _context.Orders.Include(o => o.User).Include(o => o.Items).OrderByDescending(o => o.OrderDate).ToListAsync();
            var pdf = _adminReport.GenerateOrdersPdf(orders);
            return File(pdf, "application/pdf", $"BookEase_Orders_{DateTime.Now:yyyyMMdd}.pdf");
        }

        [HttpGet]
        public async Task<IActionResult> ExportOrdersExcel()
        {
            var orders = await _context.Orders.Include(o => o.User).Include(o => o.Items).OrderByDescending(o => o.OrderDate).ToListAsync();
            var excel = _adminReport.GenerateOrdersExcel(orders);
            return File(excel, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"BookEase_Orders_{DateTime.Now:yyyyMMdd}.xlsx");
        }

        // ───── Export: Payments ─────
        [HttpGet]
        public async Task<IActionResult> ExportPaymentsPdf()
        {
            var payments = await _context.Payments.Include(p => p.Order).ThenInclude(o => o!.User).OrderByDescending(p => p.PaymentDate).ToListAsync();
            var pdf = _adminReport.GeneratePaymentsPdf(payments);
            return File(pdf, "application/pdf", $"BookEase_Payments_{DateTime.Now:yyyyMMdd}.pdf");
        }

        [HttpGet]
        public async Task<IActionResult> ExportPaymentsExcel()
        {
            var payments = await _context.Payments.Include(p => p.Order).ThenInclude(o => o!.User).OrderByDescending(p => p.PaymentDate).ToListAsync();
            var excel = _adminReport.GeneratePaymentsExcel(payments);
            return File(excel, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"BookEase_Payments_{DateTime.Now:yyyyMMdd}.xlsx");
        }

        // ───── Export: Customers ─────
        [HttpGet]
        public async Task<IActionResult> ExportCustomersPdf()
        {
            var customers = await _context.Users.Where(u => u.Role == "Customer").OrderByDescending(u => u.CreatedAt).ToListAsync();
            var pdf = _adminReport.GenerateCustomersPdf(customers);
            return File(pdf, "application/pdf", $"BookEase_Customers_{DateTime.Now:yyyyMMdd}.pdf");
        }

        [HttpGet]
        public async Task<IActionResult> ExportCustomersExcel()
        {
            var customers = await _context.Users.Where(u => u.Role == "Customer").OrderByDescending(u => u.CreatedAt).ToListAsync();
            var excel = _adminReport.GenerateCustomersExcel(customers);
            return File(excel, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"BookEase_Customers_{DateTime.Now:yyyyMMdd}.xlsx");
        }

        // ───── Export: Books ─────
        [HttpGet]
        public async Task<IActionResult> ExportBooksPdf()
        {
            var books = await _context.Books.OrderBy(b => b.Title).ToListAsync();
            var pdf = _adminReport.GenerateBooksPdf(books);
            return File(pdf, "application/pdf", $"BookEase_Books_{DateTime.Now:yyyyMMdd}.pdf");
        }

        [HttpGet]
        public async Task<IActionResult> ExportBooksExcel()
        {
            var books = await _context.Books.OrderBy(b => b.Title).ToListAsync();
            var excel = _adminReport.GenerateBooksExcel(books);
            return File(excel, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"BookEase_Books_{DateTime.Now:yyyyMMdd}.xlsx");
        }

        // ───── Export: Invoices ─────
        [HttpGet]
        public async Task<IActionResult> ExportInvoicesPdf()
        {
            var invoices = await _context.Invoices.Include(i => i.Order).ThenInclude(o => o!.User).OrderByDescending(i => i.InvoiceDate).ToListAsync();
            var pdf = _adminReport.GenerateInvoicesPdf(invoices);
            return File(pdf, "application/pdf", $"BookEase_Invoices_{DateTime.Now:yyyyMMdd}.pdf");
        }

        [HttpGet]
        public async Task<IActionResult> ExportInvoicesExcel()
        {
            var invoices = await _context.Invoices.Include(i => i.Order).ThenInclude(o => o!.User).OrderByDescending(i => i.InvoiceDate).ToListAsync();
            var excel = _adminReport.GenerateInvoicesExcel(invoices);
            return File(excel, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"BookEase_Invoices_{DateTime.Now:yyyyMMdd}.xlsx");
        }

        // ───── Export: Support ─────
        [HttpGet]
        public async Task<IActionResult> ExportSupportPdf()
        {
            var tickets = await _context.SupportRequests.Include(t => t.User).OrderByDescending(t => t.CreatedDate).ToListAsync();
            var pdf = _adminReport.GenerateSupportPdf(tickets);
            return File(pdf, "application/pdf", $"BookEase_Support_{DateTime.Now:yyyyMMdd}.pdf");
        }

        [HttpGet]
        public async Task<IActionResult> ExportSupportExcel()
        {
            var tickets = await _context.SupportRequests.Include(t => t.User).OrderByDescending(t => t.CreatedDate).ToListAsync();
            var excel = _adminReport.GenerateSupportExcel(tickets);
            return File(excel, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"BookEase_Support_{DateTime.Now:yyyyMMdd}.xlsx");
        }

        // ───── Profile ─────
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
                    ViewBag.AdminName = user.FullName;
                    ViewBag.AdminEmail = user.Email;
                }
            }
            ViewBag.ProfileMsg = TempData["ProfileMsg"];
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> UpdateProfile(string fullName)
        {
            var userId = GetUserId();
            if (userId.HasValue)
            {
                var user = await _context.Users.FindAsync(userId.Value);
                if (user != null && !string.IsNullOrWhiteSpace(fullName))
                {
                    user.FullName = fullName;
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
            else
            {
                TempData["ProfileMsg"] = "Current password is incorrect.";
            }
            return RedirectToAction("Profile");
        }

        // ───── Delete Operations ─────
        [HttpPost]
        public async Task<IActionResult> DeleteOrder(int orderId)
        {
            var order = await _context.Orders.Include(o => o.Items).Include(o => o.Payments).FirstOrDefaultAsync(o => o.Id == orderId);
            if (order != null)
            {
                _context.Orders.Remove(order);
                await _context.SaveChangesAsync();
            }
            return RedirectToAction("Orders");
        }

        // ───── Aliases ─────
        [HttpGet]
        public IActionResult Users() => RedirectToAction("Customers");
        [HttpGet]
        public IActionResult Inventory() => RedirectToAction("Books");
        [HttpGet]
        public IActionResult SystemLogs() => RedirectToAction("Dashboard");

        // ───── Inventory Management ─────
        [HttpGet]
        public async Task<IActionResult> InventoryManagement()
        {
            ViewData["Title"] = "Inventory Management";
            var books = await _inventoryReport.GetInventoryDataAsync();
            return View(books);
        }

        [HttpGet]
        public async Task<IActionResult> ExportInventoryPdf()
        {
            var books = await _inventoryReport.GetInventoryDataAsync();
            var pdf = _inventoryReport.GeneratePdf(books);
            var fileName = $"BookEase_Inventory_{DateTime.Now:yyyyMMdd}.pdf";
            return File(pdf, "application/pdf", fileName);
        }

        [HttpGet]
        public async Task<IActionResult> ExportInventoryExcel()
        {
            var books = await _inventoryReport.GetInventoryDataAsync();
            var excel = _inventoryReport.GenerateExcel(books);
            var fileName = $"BookEase_Inventory_{DateTime.Now:yyyyMMdd}.xlsx";
            return File(excel, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
        }
    }
}
