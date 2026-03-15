using BookEase.Data;
using BookEase.Models;
using BookEase.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace BookEase.Controllers
{
    [Authorize(Roles = "Admin,SuperAdmin")]
    public class AdminController : Controller
    {
        private const int BookDescriptionMaxLength = 500;
        private readonly ApplicationDbContext _context;
        private readonly InventoryReportService _inventoryReport;
        private readonly AdminReportService _adminReport;
        private readonly AuditLogService _audit;
        private readonly ErpIntegrationService _erpIntegration;
        private readonly ModuleAccessService _moduleAccess;

        public AdminController(ApplicationDbContext context, InventoryReportService inventoryReport, AdminReportService adminReport, AuditLogService audit, ErpIntegrationService erpIntegration, ModuleAccessService moduleAccess)
        {
            _context = context;
            _inventoryReport = inventoryReport;
            _adminReport = adminReport;
            _audit = audit;
            _erpIntegration = erpIntegration;
            _moduleAccess = moduleAccess;
        }

        public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            var role = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value ?? "Admin";
            if (!string.Equals(role, "SuperAdmin", StringComparison.OrdinalIgnoreCase))
            {
                var action = context.RouteData.Values["action"]?.ToString() ?? string.Empty;
                var module = ResolveModuleForAction(action);
                if (module != null && !await _moduleAccess.IsModuleEnabledAsync("Admin", module))
                {
                    TempData["AccessDenied"] = "This module is currently disabled by Super Admin.";
                    context.Result = RedirectToAction("Dashboard");
                    return;
                }
            }

            await next();
        }

        private static string? ResolveModuleForAction(string action) => action switch
        {
            "Customers" or "StaffAccounts" or "Profile" or "UpdateProfile" or "UpdatePassword" => ModuleAccessService.AccountManagement,
            "Orders" or "UpdateOrderStatus" or "CancelOrder" or "DeleteOrder" => ModuleAccessService.OrderAndBillingInquiry,
            "Support" or "UpdateTicketStatus" or "UpdateTicketPriority" or "DeleteTicket" or "TicketChat" or "ReplyTicket" => ModuleAccessService.SupportRequests,
            "Reports" or "InventoryManagement" or "ExportInventoryPdf" or "ExportInventoryExcel" or "UpdateInventoryItem" => ModuleAccessService.SelfServiceReports,
            "Payments" or "UpdatePaymentStatus" or "Invoices" or "DeleteInvoice" or "ApproveRefund" => ModuleAccessService.BillingAndInvoiceManagement,
            _ => null
        };

        private static string NormalizeBookDescription(string? description)
        {
            var value = (description ?? string.Empty).Trim();
            return value.Length <= BookDescriptionMaxLength ? value : value[..BookDescriptionMaxLength];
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
            var pendingOrders = await _context.Orders.Where(o => o.IsActive).CountAsync(o => o.ShippingStatus == "Pending");
            var processingOrders = await _context.Orders.Where(o => o.IsActive).CountAsync(o => o.ShippingStatus == "Processing");
            var openTickets = await _context.SupportRequests.Where(t => t.IsActive).CountAsync(t => t.Status == "Pending");
            var newCustomers = await _context.Users.Where(u => u.IsActive).CountAsync(u => u.Role == "Customer" && u.CreatedAt >= DateTime.UtcNow.AddDays(-7));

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
            ViewBag.TotalOrders = await _context.Orders.Where(o => o.IsActive).CountAsync();
            ViewBag.TotalUsers = await _context.Users.Where(u => u.IsActive).CountAsync();
            ViewBag.TotalCustomers = await _context.Users.Where(u => u.IsActive).CountAsync(u => u.Role == "Customer");
            ViewBag.TotalStaff = await _context.Users.Where(u => u.IsActive).CountAsync(u => u.Role == "Staff");
            ViewBag.TotalBooks = await _context.Books.Where(b => b.IsActive).CountAsync();
            ViewBag.InventoryAlerts = await (
                from i in _context.Inventory
                join b in _context.Books.Where(x => x.IsActive) on i.BookId equals b.Id
                where i.Quantity > 0 && i.Quantity <= i.LowStockThreshold
                select i.Id
            ).CountAsync();
            ViewBag.OutOfStockCount = await (
                from i in _context.Inventory
                join b in _context.Books.Where(x => x.IsActive) on i.BookId equals b.Id
                where i.Quantity == 0
                select i.Id
            ).CountAsync();
            var last24Hours = DateTime.UtcNow.AddHours(-24);
            ViewBag.SecurityAlerts24h = await _context.AuditLogs.CountAsync(l =>
                l.Timestamp >= last24Hours &&
                l.Module == "Security" &&
                (l.Action == "Login Failed" || l.Action == "Failed Login"));

            // Net Sales ERP logic: Total Paid Invoices - Total Refunded Amount
            var paidInvoiceAmount = await _context.Invoices
                .Where(i => i.IsActive && i.InvoiceStatus == "Issued" && i.Order != null && i.Order.PaymentStatus == "Paid")
                .SumAsync(i => i.Amount);
            var refundedAmount = await _context.Payments
                .Where(p => p.IsActive && p.PaymentStatus == "Refunded")
                .SumAsync(p => p.Amount);
            ViewBag.TotalSalesNet = paidInvoiceAmount - refundedAmount;
            ViewBag.TotalRevenue = paidInvoiceAmount - refundedAmount;

            ViewBag.PendingOrders = await _context.Orders.Where(o => o.IsActive).CountAsync(o => o.ShippingStatus == "Pending" || o.ShippingStatus == "Processing");
            ViewBag.OpenTickets = await _context.SupportRequests.Where(t => t.IsActive).CountAsync(t => t.Status == "Open");
            ViewBag.ShippedOrders = await _context.Orders.Where(o => o.IsActive).CountAsync(o => o.ShippingStatus == "Shipped");
            ViewBag.DeliveredOrders = await _context.Orders.Where(o => o.IsActive).CountAsync(o => o.ShippingStatus == "Delivered");
            ViewBag.RefundedOrders = await _context.Orders.Where(o => o.IsActive).CountAsync(o => o.PaymentStatus == "Refunded");
            ViewBag.CancelledOrders = await _context.Orders.Where(o => o.IsActive).CountAsync(o => o.ShippingStatus == "Cancelled");
            ViewBag.PendingRefundTickets = await _context.SupportRequests.Where(t => t.IsActive).CountAsync(t =>
                (t.Status == "Pending" || t.Status == "In Review" || t.Status == "Return Authorized") &&
                (
                    t.Subject.Contains("Refund") ||
                    t.Subject.Contains("Cancellation") ||
                    t.Subject.Contains("Damaged Goods Claim")
                ));

            ViewBag.RecentOrders = await _context.Orders.Where(o => o.IsActive)
                .Include(o => o.User)
                .OrderByDescending(o => o.OrderDate)
                .Take(5)
                .ToListAsync();

            ViewBag.RecentTickets = await _context.SupportRequests.Where(t => t.IsActive)
                .Include(t => t.User)
                .OrderByDescending(t => t.CreatedDate)
                .Take(4)
                .ToListAsync();

            var currentMonth = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1);
            var monthBuckets = Enumerable.Range(0, 12)
                .Select(offset => currentMonth.AddMonths(offset - 11))
                .ToList();
            var chartStart = monthBuckets.First();
            var chartEnd = currentMonth.AddMonths(1);

            var paidInvoiceRows = await _context.Invoices
                .Where(i =>
                    i.IsActive &&
                    i.InvoiceStatus == "Issued" &&
                    i.Order != null &&
                    i.Order.PaymentStatus == "Paid" &&
                    i.InvoiceDate >= chartStart &&
                    i.InvoiceDate < chartEnd)
                .Select(i => new { i.InvoiceDate, i.Amount })
                .ToListAsync();

            var paidInvoiceByMonth = paidInvoiceRows
                .GroupBy(i => new DateTime(i.InvoiceDate.Year, i.InvoiceDate.Month, 1))
                .ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));

            ViewBag.MonthlySalesLabels = monthBuckets.Select(m => m.ToString("MMM")).ToList();
            ViewBag.MonthlySalesMonthKeys = monthBuckets.Select(m => m.ToString("yyyy-MM-01")).ToList();
            ViewBag.MonthlySalesData = monthBuckets
                .Select(m => Math.Round(paidInvoiceByMonth.GetValueOrDefault(m, 0m), 2))
                .ToList();

            return View();
        }

        // ───── Staff Accounts ─────
        [HttpGet]
        public async Task<IActionResult> StaffAccounts()
        {
            ViewData["Title"] = "Staff Accounts";
            ViewBag.Staff = await _context.Users.Where(u => u.IsActive && u.Role == "Staff").OrderByDescending(u => u.CreatedAt).ToListAsync();
            return View();
        }

        // ───── Customer Management ─────
        [HttpGet]
        public async Task<IActionResult> Customers()
        {
            ViewData["Title"] = "Customer Management";
            ViewBag.Customers = await _context.Users.Where(u => u.IsActive && u.Role == "Customer").OrderByDescending(u => u.CreatedAt).ToListAsync();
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
                var oneYearAgo = DateTime.UtcNow.AddYears(-1);
                var canArchive = !string.Equals(user.Status, "Active", StringComparison.OrdinalIgnoreCase) || user.CreatedAt <= oneYearAgo;
                if (!canArchive)
                {
                    TempData["CustMsg"] = "Customer can be archived only if inactive/deactivated or older than one year.";
                    return RedirectToAction("Customers");
                }

                user.IsActive = false;
                await _context.SaveChangesAsync();
                await _audit.LogAsync("Archive", "Users", $"Archived customer: {user.FullName}");
                TempData["CustMsg"] = $"Customer \"{user.FullName}\" has been archived.";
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
                Description = NormalizeBookDescription(description),
                Price = price,
                Stock = stock,
                ImageUrl = imageUrl?.Trim() ?? "",
                Category = category?.Trim() ?? "General",
                PublishedDate = DateTime.UtcNow
            };

            _context.Books.Add(book);
            await _context.SaveChangesAsync();

            var inventory = await _context.Inventory.FirstOrDefaultAsync(i => i.BookId == book.Id);
            if (inventory == null)
            {
                _context.Inventory.Add(new Inventory
                {
                    BookId = book.Id,
                    Quantity = stock,
                    LowStockThreshold = 5,
                    LastUpdated = DateTime.UtcNow
                });
            }
            else
            {
                inventory.Quantity = stock;
                inventory.LastUpdated = DateTime.UtcNow;
            }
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

            var previousStock = book.Stock;
            book.Title = title?.Trim() ?? book.Title;
            book.Author = author?.Trim() ?? book.Author;
            book.ISBN = isbn?.Trim() ?? book.ISBN;
            if (description != null) book.Description = NormalizeBookDescription(description);
            book.Price = price;
            book.Stock = stock;
            if (imageUrl != null) book.ImageUrl = imageUrl.Trim();
            if (!string.IsNullOrWhiteSpace(category)) book.Category = category.Trim();

            var inventory = await _context.Inventory.FirstOrDefaultAsync(i => i.BookId == book.Id);
            if (inventory == null)
            {
                _context.Inventory.Add(new Inventory
                {
                    BookId = book.Id,
                    Quantity = stock,
                    LowStockThreshold = 5,
                    LastUpdated = DateTime.UtcNow
                });
            }
            else
            {
                inventory.Quantity = stock;
                if (previousStock != stock)
                    inventory.LastUpdated = DateTime.UtcNow;
            }

            await _context.SaveChangesAsync();
            await _audit.LogAsync("Update", "Books", $"Updated book: {book.Title}");
            var actorEmail = User.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value ?? "unknown";
            var actorRole = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value ?? "Admin";
            await _audit.LogAsync("Update", "Security", $"Book edited in Book Management by {actorRole} ({actorEmail}): {book.Title} (ID: {book.Id})");
            TempData["BookMsg"] = $"\"{book.Title}\" updated successfully!";
            return RedirectToAction("Books");
        }

        [HttpPost]
        public async Task<IActionResult> DeleteBook(int bookId)
        {
            var book = await _context.Books.FindAsync(bookId);
            if (book != null)
            {
                book.IsActive = false;
                await _context.SaveChangesAsync();
                await _audit.LogAsync("Archive", "Books", $"Archived book: {book.Title}");
                TempData["BookMsg"] = $"\"{book.Title}\" archived from catalog.";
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
                var inventory = await _context.Inventory.FirstOrDefaultAsync(i => i.BookId == book.Id);
                if (inventory == null)
                {
                    _context.Inventory.Add(new Inventory
                    {
                        BookId = book.Id,
                        Quantity = stock,
                        LowStockThreshold = 5,
                        LastUpdated = DateTime.UtcNow
                    });
                }
                else
                {
                    inventory.Quantity = stock;
                    inventory.LastUpdated = DateTime.UtcNow;
                }
                await _context.SaveChangesAsync();
                TempData["BookMsg"] = $"Stock for \"{book.Title}\" updated to {stock}.";
            }
            return RedirectToAction("Books");
        }

        [HttpGet]
        public async Task<IActionResult> FetchByIsbn(string isbn)
        {
            if (string.IsNullOrWhiteSpace(isbn))
                return Json(new { success = false, message = "ISBN is required." });

            try
            {
                var apiKey = HttpContext.RequestServices.GetRequiredService<IConfiguration>()["GoogleBooks:ApiKey"] ?? "";
                var cleanIsbn = isbn.Replace("-", "").Replace(" ", "");
                var url = $"https://www.googleapis.com/books/v1/volumes?q=isbn:{cleanIsbn}&maxResults=1";
                if (!string.IsNullOrWhiteSpace(apiKey))
                    url += $"&key={apiKey}";

                using var http = new HttpClient();
                var response = await http.GetAsync(url);
                var json = await response.Content.ReadAsStringAsync();
                var data = System.Text.Json.JsonSerializer.Deserialize<GoogleBooksApiResponse>(json, new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });

                if (data?.Items == null || data.Items.Count == 0)
                    return Json(new { success = false, message = "No book found for this ISBN." });

                var vol = data.Items[0].VolumeInfo;
                if (vol == null)
                    return Json(new { success = false, message = "No volume info returned." });

                var thumb = vol.ImageLinks?.Thumbnail ?? vol.ImageLinks?.SmallThumbnail ?? "";
                if (thumb.StartsWith("http://")) thumb = "https://" + thumb[7..];

                var listPrice = vol.PageCount > 0 ? 299 + (Math.Abs((data.Items[0].Id + vol.Title).GetHashCode()) % 451) : 399;

                return Json(new
                {
                    success = true,
                    title = vol.Title ?? "",
                    authors = vol.Authors != null ? string.Join(", ", vol.Authors) : "",
                    description = vol.Description ?? "",
                    thumbnail = thumb,
                    category = vol.Categories?.FirstOrDefault() ?? "General",
                    pageCount = vol.PageCount,
                    publisher = vol.Publisher ?? "",
                    publishedDate = vol.PublishedDate ?? "",
                    suggestedPrice = (decimal)listPrice
                });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = $"API error: {ex.Message}" });
            }
        }

        // ───── Orders Monitoring (read-only, staff manages orders) ─────
        [HttpGet]
        public async Task<IActionResult> Orders()
        {
            ViewData["Title"] = "Orders Monitoring";
            ViewBag.Orders = await _context.Orders.Where(o => o.IsActive)
                .Include(o => o.User)
                .Include(o => o.Items)
                .Include(o => o.Payments)
                .OrderByDescending(o => o.OrderDate)
                .ToListAsync();

            ViewBag.TotalOrders = await _context.Orders.Where(o => o.IsActive).CountAsync();
            ViewBag.PendingOrders = await _context.Orders.Where(o => o.IsActive).CountAsync(o => o.ShippingStatus == "Pending");
            ViewBag.ProcessingOrders = await _context.Orders.Where(o => o.IsActive).CountAsync(o => o.ShippingStatus == "Processing");
            ViewBag.ShippedOrders = await _context.Orders.Where(o => o.IsActive).CountAsync(o => o.ShippingStatus == "Shipped");
            ViewBag.DeliveredOrders = await _context.Orders.Where(o => o.IsActive).CountAsync(o => o.ShippingStatus == "Delivered");
            ViewBag.CancelledOrders = await _context.Orders.Where(o => o.IsActive).CountAsync(o => o.ShippingStatus == "Cancelled");
            var paidRevenue = await _context.Payments.Where(p => p.IsActive && p.PaymentStatus == "Paid").SumAsync(p => p.Amount);
            var refundedRevenue = await _context.Payments.Where(p => p.IsActive && p.PaymentStatus == "Refunded").SumAsync(p => p.Amount);
            ViewBag.TotalRevenue = paidRevenue - refundedRevenue;

            return View();
        }

        [HttpPost]
        public async Task<IActionResult> UpdateOrderStatus(int orderId, string? paymentStatus, string? shippingStatus)
        {
            var order = await _context.Orders.Include(o => o.Items).FirstOrDefaultAsync(o => o.Id == orderId);
            if (order != null)
            {
                if (string.Equals(shippingStatus, "Cancelled", StringComparison.OrdinalIgnoreCase))
                {
                    var cancelled = await _erpIntegration.HandleOrderCancellationAsync(orderId, "Admin");
                    TempData["OrderMsg"] = cancelled
                        ? $"Order #{order.OrderNumber} has been cancelled and inventory synced."
                        : $"Order #{order.OrderNumber} cannot be cancelled after delivery.";
                    return RedirectToAction("Orders");
                }

                var previousShipping = order.ShippingStatus;
                var previousPayment = order.PaymentStatus;

                if (!string.IsNullOrWhiteSpace(paymentStatus)) order.PaymentStatus = paymentStatus;
                if (!string.IsNullOrWhiteSpace(shippingStatus))
                {
                    order.ShippingStatus = shippingStatus;

                    if (shippingStatus == "Shipped" && previousShipping != "Shipped")
                        order.ShippedDate = DateTime.UtcNow;

                    if (shippingStatus == "Delivered" && previousShipping != "Delivered")
                        order.DeliveredDate = DateTime.UtcNow;
                }

                await _context.SaveChangesAsync();
                if (order.PaymentStatus == "Paid" && previousPayment != "Paid")
                {
                    await _erpIntegration.EnsureInvoiceAndSyncForOrderAsync(order.Id);
                }
                if (string.Equals(order.ShippingStatus, "Returned", StringComparison.OrdinalIgnoreCase))
                {
                    await _erpIntegration.ApproveReturnAsync(order.Id, null, "Admin");
                }

                await _audit.LogAsync("Update", "Orders", $"Admin updated order #{order.OrderNumber}: Payment={order.PaymentStatus}, Shipping={order.ShippingStatus}");
                TempData["OrderMsg"] = $"Order #{order.OrderNumber} marked as {order.ShippingStatus}.";
            }
            return RedirectToAction("Orders");
        }

        [HttpPost]
        public async Task<IActionResult> CancelOrder(int orderId)
        {
            var order = await _context.Orders.FindAsync(orderId);
            if (order != null)
            {
                var cancelled = await _erpIntegration.HandleOrderCancellationAsync(orderId, "Admin");
                TempData["OrderMsg"] = cancelled
                    ? $"Order #{order.OrderNumber} has been cancelled and inventory restored."
                    : $"Order #{order.OrderNumber} cannot be cancelled after delivery.";
            }
            return RedirectToAction("Orders");
        }

        [HttpPost]
        public async Task<IActionResult> ApproveRefund(int orderId, bool markVoided = false)
        {
            var order = await _context.Orders.FindAsync(orderId);
            if (order == null)
            {
                TempData["TicketMsg"] = "Order not found for refund approval.";
                return RedirectToAction("Support");
            }

            var ok = await _erpIntegration.ApproveRefundAsync(orderId, markVoided, "Admin");
            TempData["TicketMsg"] = ok
                ? $"Billing updated for order #{order.OrderNumber}: {(markVoided ? "Voided" : "Refunded")}."
                : $"Failed to update billing for order #{order.OrderNumber}.";

            return RedirectToAction("Support");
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
                if (status == "Paid")
                {
                    payment.PaymentDate = DateTime.UtcNow;
                    var order = await _context.Orders.FindAsync(payment.OrderId);
                    if (order != null)
                    {
                        order.PaymentStatus = "Paid";
                    }
                }

                await _context.SaveChangesAsync();
                if (status == "Paid")
                {
                    await _erpIntegration.EnsureInvoiceAndSyncForOrderAsync(payment.OrderId);
                }

                await _audit.LogAsync("Update", "Payments", $"Admin marked payment #{payment.Id} as {status}");
                TempData["PayMsg"] = $"Payment #{payment.Id} marked as {status}.";
            }
            return RedirectToAction("Payments");
        }

        // ───── Invoices ─────
        [HttpGet]
        public async Task<IActionResult> Invoices(string? status)
        {
            ViewData["Title"] = "Invoice Management";
            var query = _context.Invoices
                .Where(i => i.IsActive)
                .Include(i => i.Order)
                .ThenInclude(o => o!.User)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(status))
            {
                switch (status.Trim().ToLowerInvariant())
                {
                    case "paid":
                        query = query.Where(i => i.InvoiceStatus == "Issued" && i.Order != null && i.Order.PaymentStatus == "Paid");
                        break;
                    case "refunded":
                        query = query.Where(i => i.InvoiceStatus == "Refunded" || (i.Order != null && i.Order.PaymentStatus == "Refunded"));
                        break;
                    case "cancelled":
                        query = query.Where(i => i.InvoiceStatus == "Cancelled" || (i.Order != null && i.Order.ShippingStatus == "Cancelled"));
                        break;
                    case "voided":
                        query = query.Where(i => i.InvoiceStatus == "Voided");
                        break;
                    case "pendingprocessing":
                        query = query.Where(i => i.Order != null && (i.Order.ShippingStatus == "Pending" || i.Order.ShippingStatus == "Processing"));
                        break;
                    case "shipped":
                        query = query.Where(i => i.Order != null && i.Order.ShippingStatus == "Shipped");
                        break;
                    case "delivered":
                        query = query.Where(i => i.Order != null && i.Order.ShippingStatus == "Delivered");
                        break;
                }
            }

            ViewBag.Invoices = await query.OrderByDescending(i => i.InvoiceDate).ToListAsync();
            ViewBag.InvoiceStatusFilter = status ?? string.Empty;
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> DeleteInvoice(int invoiceId)
        {
            var invoice = await _context.Invoices.FindAsync(invoiceId);
            if (invoice != null)
            {
                var effectiveStatus = invoice.InvoiceStatus == "Issued"
                    ? (await _context.Orders.Where(o => o.Id == invoice.OrderId).Select(o => o.PaymentStatus).FirstOrDefaultAsync() ?? "Pending")
                    : invoice.InvoiceStatus;

                var canArchive = effectiveStatus == "Cancelled" || effectiveStatus == "Refunded" || effectiveStatus == "Voided";
                if (!canArchive)
                {
                    TempData["InvMsg"] = "Only Cancelled, Refunded, or Voided invoices can be archived.";
                    return RedirectToAction("Invoices");
                }

                invoice.IsActive = false;
                await _context.SaveChangesAsync();
                await _audit.LogAsync("Archive", "Invoices", $"Archived invoice #{invoiceId}");
                TempData["InvMsg"] = "Invoice archived.";
            }
            return RedirectToAction("Invoices");
        }

        // ───── Support ─────
        [HttpGet]
        public async Task<IActionResult> Support()
        {
            ViewData["Title"] = "Support Monitoring";
            ViewBag.Tickets = await _context.SupportRequests.Where(t => t.IsActive).Include(t => t.User).OrderByDescending(t => t.CreatedDate).ToListAsync();
            ViewBag.OpenCount = await _context.SupportRequests.Where(t => t.IsActive).CountAsync(t => t.Status == "Pending");
            ViewBag.InProgressCount = await _context.SupportRequests.Where(t => t.IsActive).CountAsync(t => t.Status == "Replied" || t.Status == "In Review");
            ViewBag.ResolvedCount = await _context.SupportRequests.Where(t => t.IsActive).CountAsync(t => t.Status == "Closed");
            ViewBag.ClosedCount = await _context.SupportRequests.Where(t => t.IsActive).CountAsync(t => t.Status == "Closed");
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
            var ticket = await _context.SupportRequests.FirstOrDefaultAsync(t => t.Id == ticketId);
            if (ticket != null)
            {
                var canArchive = ticket.Status == "Closed" || ticket.Status == "Resolved" || ticket.Status == "Rejected";
                if (!canArchive)
                {
                    TempData["TicketMsg"] = "Only resolved or closed claims/tickets can be archived.";
                    return RedirectToAction("Support");
                }

                ticket.IsActive = false;
                await _context.SaveChangesAsync();
                await _audit.LogAsync("Archive", "Support", $"Archived ticket #{ticketId}");
                TempData["TicketMsg"] = "Ticket archived.";
            }
            return RedirectToAction("Support");
        }

        [HttpGet]
        public async Task<IActionResult> TicketChat(int id)
        {
            ViewData["Title"] = "Ticket Conversation";
            var ticket = await _context.SupportRequests
                .Include(t => t.User)
                .Include(t => t.Order)
                .Include(t => t.Replies.OrderBy(r => r.CreatedDate))
                .FirstOrDefaultAsync(t => t.Id == id);

            if (ticket != null)
            {
                ticket.IsViewed = true;
                if (string.Equals(ticket.Status, "Pending", StringComparison.OrdinalIgnoreCase))
                {
                    ticket.Status = "In Review";
                }
                await _context.SaveChangesAsync();
            }
            ViewBag.Ticket = ticket;
            return View();
        }

        [HttpPost]
        public IActionResult ReplyTicket(int ticketId, string message)
        {
            TempData["TicketMsg"] = "Admin view is monitoring-only. Please reply from Staff Support Inbox.";
            return RedirectToAction("TicketChat", new { id = ticketId });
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
                .Where(o => o.IsActive && o.OrderDate >= todayStart && o.PaymentStatus == "Paid")
                .Include(o => o.Items)
                .ToListAsync();
            var dailyGross = dailyOrders.Sum(o => o.TotalAmount);
            var dailyRefunds = await _context.Payments
                .Where(p => p.IsActive && p.PaymentStatus == "Refunded" && p.PaymentDate >= todayStart)
                .SumAsync(p => p.Amount);
            ViewBag.DailyRevenue = dailyGross - dailyRefunds;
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
                .Where(o => o.IsActive && o.OrderDate >= monthStart && o.PaymentStatus == "Paid")
                .Include(o => o.Items)
                .ToListAsync();
            var monthlyGross = monthlyOrders.Sum(o => o.TotalAmount);
            var monthlyRefunds = await _context.Payments
                .Where(p => p.IsActive && p.PaymentStatus == "Refunded" && p.PaymentDate >= monthStart)
                .SumAsync(p => p.Amount);
            ViewBag.MonthlyRevenue = monthlyGross - monthlyRefunds;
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
                .Where(o => o.IsActive && o.OrderDate >= yearStart && o.PaymentStatus == "Paid")
                .Include(o => o.Items)
                .ToListAsync();
            var yearlyGross = yearlyOrders.Sum(o => o.TotalAmount);
            var yearlyRefunds = await _context.Payments
                .Where(p => p.IsActive && p.PaymentStatus == "Refunded" && p.PaymentDate >= yearStart)
                .SumAsync(p => p.Amount);
            ViewBag.YearlyRevenue = yearlyGross - yearlyRefunds;
            ViewBag.YearlyTopBooks = yearlyOrders
                .SelectMany(o => o.Items ?? new())
                .GroupBy(i => i.BookTitle)
                .Select(g => new { Title = g.Key, Qty = g.Sum(x => x.Quantity) })
                .OrderByDescending(x => x.Qty)
                .Take(5)
                .ToList();

            // Order stats
            ViewBag.TotalOrderCount = await _context.Orders.Where(o => o.IsActive).CountAsync();
            ViewBag.CompletedOrders = await _context.Orders.Where(o => o.IsActive).CountAsync(o => o.ShippingStatus == "Delivered");
            ViewBag.CancelledOrders = await _context.Orders.Where(o => o.IsActive).CountAsync(o => o.ShippingStatus == "Cancelled");
            ViewBag.ProcessingOrders = await _context.Orders.Where(o => o.IsActive).CountAsync(o => o.ShippingStatus == "Processing" || o.ShippingStatus == "Pending" || o.ShippingStatus == "Shipped");

            // Payment stats
            ViewBag.PaidTotal = await _context.Payments.Where(p => p.IsActive && p.PaymentStatus == "Paid").SumAsync(p => p.Amount);
            ViewBag.PendingTotal = await _context.Payments.Where(p => p.IsActive && p.PaymentStatus == "Pending").SumAsync(p => p.Amount);
            ViewBag.RefundTotal = await _context.Payments.Where(p => p.IsActive && p.PaymentStatus == "Refunded").SumAsync(p => p.Amount);

            // Customer stats
            ViewBag.NewCustomersMonth = await _context.Users.Where(u => u.IsActive).CountAsync(u => u.Role == "Customer" && u.CreatedAt >= monthStart);
            ViewBag.ActiveCustomers = await _context.Users.Where(u => u.IsActive).CountAsync(u => u.Role == "Customer" && u.Status == "Active");
            ViewBag.InactiveCustomers = await _context.Users.Where(u => u.IsActive).CountAsync(u => u.Role == "Customer" && u.Status != "Active");

            // Support stats
            ViewBag.OpenTickets = await _context.SupportRequests.Where(t => t.IsActive).CountAsync(t => t.Status == "Open");
            ViewBag.InProgressTickets = await _context.SupportRequests.Where(t => t.IsActive).CountAsync(t => t.Status == "In Progress");
            ViewBag.ResolvedTickets = await _context.SupportRequests.Where(t => t.IsActive).CountAsync(t => t.Status == "Resolved" || t.Status == "Closed");

            // Cancellation reason analytics for self-service reporting
            var cancellationReasonRaw = await _context.Orders
                .Where(o => o.ShippingStatus == "Cancelled" && !string.IsNullOrWhiteSpace(o.CancellationReason))
                .Select(o => o.CancellationReason!)
                .ToListAsync();
            ViewBag.CancellationReasonSummary = cancellationReasonRaw
                .Select(r => r.Split("||", 2, StringSplitOptions.None)[0].Trim())
                .Where(r => !string.IsNullOrWhiteSpace(r))
                .GroupBy(r => r)
                .Select(g => new { Reason = g.Key, Count = g.Count() })
                .OrderByDescending(x => x.Count)
                .Take(8)
                .ToList();

            return View();
        }

        // ───── Export: Orders ─────
        [HttpGet]
        public async Task<IActionResult> ExportOrdersPdf(DateTime? from, DateTime? to)
        {
            var ordersQuery = _context.Orders
                .Where(o => o.IsActive)
                .Include(o => o.User)
                .Include(o => o.Items)
                .AsQueryable();

            if (from.HasValue)
                ordersQuery = ordersQuery.Where(o => o.OrderDate >= from.Value.Date);
            if (to.HasValue)
            {
                var endExclusive = to.Value.Date.AddDays(1);
                ordersQuery = ordersQuery.Where(o => o.OrderDate < endExclusive);
            }

            var orders = await ordersQuery.OrderByDescending(o => o.OrderDate).ToListAsync();
            var pdf = _adminReport.GenerateOrdersPdf(orders);
            return File(pdf, "application/pdf", $"BookEase_Orders_{DateTime.Now:yyyyMMdd}.pdf");
        }

        [HttpGet]
        public async Task<IActionResult> ExportOrdersExcel(DateTime? from, DateTime? to)
        {
            var ordersQuery = _context.Orders
                .Where(o => o.IsActive)
                .Include(o => o.User)
                .Include(o => o.Items)
                .AsQueryable();

            if (from.HasValue)
                ordersQuery = ordersQuery.Where(o => o.OrderDate >= from.Value.Date);
            if (to.HasValue)
            {
                var endExclusive = to.Value.Date.AddDays(1);
                ordersQuery = ordersQuery.Where(o => o.OrderDate < endExclusive);
            }

            var orders = await ordersQuery.OrderByDescending(o => o.OrderDate).ToListAsync();
            var excel = _adminReport.GenerateOrdersExcel(orders);
            return File(excel, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"BookEase_Orders_{DateTime.Now:yyyyMMdd}.xlsx");
        }

        // ───── Export: Payments ─────
        [HttpGet]
        public async Task<IActionResult> ExportPaymentsPdf(DateTime? from, DateTime? to)
        {
            var paymentsQuery = _context.Payments
                .Where(p => p.IsActive)
                .Include(p => p.Order)
                .ThenInclude(o => o!.User)
                .AsQueryable();

            if (from.HasValue)
                paymentsQuery = paymentsQuery.Where(p => p.PaymentDate >= from.Value.Date);
            if (to.HasValue)
            {
                var endExclusive = to.Value.Date.AddDays(1);
                paymentsQuery = paymentsQuery.Where(p => p.PaymentDate < endExclusive);
            }

            var payments = await paymentsQuery.OrderByDescending(p => p.PaymentDate).ToListAsync();
            var pdf = _adminReport.GeneratePaymentsPdf(payments);
            return File(pdf, "application/pdf", $"BookEase_Payments_{DateTime.Now:yyyyMMdd}.pdf");
        }

        [HttpGet]
        public async Task<IActionResult> ExportPaymentsExcel(DateTime? from, DateTime? to)
        {
            var paymentsQuery = _context.Payments
                .Where(p => p.IsActive)
                .Include(p => p.Order)
                .ThenInclude(o => o!.User)
                .AsQueryable();

            if (from.HasValue)
                paymentsQuery = paymentsQuery.Where(p => p.PaymentDate >= from.Value.Date);
            if (to.HasValue)
            {
                var endExclusive = to.Value.Date.AddDays(1);
                paymentsQuery = paymentsQuery.Where(p => p.PaymentDate < endExclusive);
            }

            var payments = await paymentsQuery.OrderByDescending(p => p.PaymentDate).ToListAsync();
            var excel = _adminReport.GeneratePaymentsExcel(payments);
            return File(excel, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"BookEase_Payments_{DateTime.Now:yyyyMMdd}.xlsx");
        }

        // ───── Export: Customers ─────
        [HttpGet]
        public async Task<IActionResult> ExportCustomersPdf()
        {
            var customers = await _context.Users.Where(u => u.IsActive && u.Role == "Customer").OrderByDescending(u => u.CreatedAt).ToListAsync();
            var pdf = _adminReport.GenerateCustomersPdf(customers);
            return File(pdf, "application/pdf", $"BookEase_Customers_{DateTime.Now:yyyyMMdd}.pdf");
        }

        [HttpGet]
        public async Task<IActionResult> ExportCustomersExcel()
        {
            var customers = await _context.Users.Where(u => u.IsActive && u.Role == "Customer").OrderByDescending(u => u.CreatedAt).ToListAsync();
            var excel = _adminReport.GenerateCustomersExcel(customers);
            return File(excel, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"BookEase_Customers_{DateTime.Now:yyyyMMdd}.xlsx");
        }

        // ───── Export: Books ─────
        [HttpGet]
        public async Task<IActionResult> ExportBooksPdf()
        {
            var books = await _context.Books.Where(b => b.IsActive).OrderBy(b => b.Title).ToListAsync();
            var pdf = _adminReport.GenerateBooksPdf(books);
            return File(pdf, "application/pdf", $"BookEase_Books_{DateTime.Now:yyyyMMdd}.pdf");
        }

        [HttpGet]
        public async Task<IActionResult> ExportBooksExcel()
        {
            var books = await _context.Books.Where(b => b.IsActive).OrderBy(b => b.Title).ToListAsync();
            var excel = _adminReport.GenerateBooksExcel(books);
            return File(excel, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"BookEase_Books_{DateTime.Now:yyyyMMdd}.xlsx");
        }

        // ───── Export: Invoices ─────
        [HttpGet]
        public async Task<IActionResult> ExportInvoicesPdf(DateTime? from, DateTime? to)
        {
            var invoicesQuery = _context.Invoices
                .Where(i => i.IsActive)
                .Include(i => i.Order)
                .ThenInclude(o => o!.User)
                .AsQueryable();

            if (from.HasValue)
                invoicesQuery = invoicesQuery.Where(i => i.InvoiceDate >= from.Value.Date);
            if (to.HasValue)
            {
                var endExclusive = to.Value.Date.AddDays(1);
                invoicesQuery = invoicesQuery.Where(i => i.InvoiceDate < endExclusive);
            }

            var invoices = await invoicesQuery.OrderByDescending(i => i.InvoiceDate).ToListAsync();
            var pdf = _adminReport.GenerateInvoicesPdf(invoices);
            return File(pdf, "application/pdf", $"BookEase_Invoices_{DateTime.Now:yyyyMMdd}.pdf");
        }

        [HttpGet]
        public async Task<IActionResult> ExportInvoicesExcel(DateTime? from, DateTime? to)
        {
            var invoicesQuery = _context.Invoices
                .Where(i => i.IsActive)
                .Include(i => i.Order)
                .ThenInclude(o => o!.User)
                .AsQueryable();

            if (from.HasValue)
                invoicesQuery = invoicesQuery.Where(i => i.InvoiceDate >= from.Value.Date);
            if (to.HasValue)
            {
                var endExclusive = to.Value.Date.AddDays(1);
                invoicesQuery = invoicesQuery.Where(i => i.InvoiceDate < endExclusive);
            }

            var invoices = await invoicesQuery.OrderByDescending(i => i.InvoiceDate).ToListAsync();
            var excel = _adminReport.GenerateInvoicesExcel(invoices);
            return File(excel, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"BookEase_Invoices_{DateTime.Now:yyyyMMdd}.xlsx");
        }

        // ───── Export: Support ─────
        [HttpGet]
        public async Task<IActionResult> ExportSupportPdf()
        {
            var tickets = await _context.SupportRequests.Where(t => t.IsActive).Include(t => t.User).OrderByDescending(t => t.CreatedDate).ToListAsync();
            var pdf = _adminReport.GenerateSupportPdf(tickets);
            return File(pdf, "application/pdf", $"BookEase_Support_{DateTime.Now:yyyyMMdd}.pdf");
        }

        [HttpGet]
        public async Task<IActionResult> ExportSupportExcel()
        {
            var tickets = await _context.SupportRequests.Where(t => t.IsActive).Include(t => t.User).OrderByDescending(t => t.CreatedDate).ToListAsync();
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
            var order = await _context.Orders.FirstOrDefaultAsync(o => o.Id == orderId);
            if (order != null)
            {
                var canArchive = order.ShippingStatus == "Delivered" || order.ShippingStatus == "Returned" || order.ShippingStatus == "Cancelled";
                if (!canArchive)
                {
                    TempData["OrderMsg"] = "Only Delivered, Returned, or Cancelled orders can be archived.";
                    return RedirectToAction("Orders");
                }

                order.IsActive = false;
                await _context.SaveChangesAsync();
                TempData["OrderMsg"] = $"Order #{order.OrderNumber} has been archived.";
            }
            return RedirectToAction("Orders");
        }

        // ───── Restore Endpoints ─────
        [HttpGet]
        public async Task<IActionResult> ArchivedCustomers()
        {
            ViewData["Title"] = "Archived Customers";
            ViewBag.Customers = await _context.Users.Where(u => !u.IsActive && u.Role == "Customer").OrderByDescending(u => u.CreatedAt).ToListAsync();
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> RestoreCustomer(int customerId)
        {
            var user = await _context.Users.FindAsync(customerId);
            if (user != null && user.Role == "Customer")
            {
                user.IsActive = true;
                await _context.SaveChangesAsync();
                await _audit.LogAsync("Restore", "Users", $"Restored customer: {user.FullName}");
                TempData["CustMsg"] = $"Customer \"{user.FullName}\" has been restored.";
            }
            return RedirectToAction("ArchivedCustomers");
        }

        [HttpGet]
        public async Task<IActionResult> ArchivedBooks()
        {
            ViewData["Title"] = "Archived Books";
            ViewBag.Books = await _context.Books.Where(b => !b.IsActive).OrderBy(b => b.Id).ToListAsync();
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> RestoreBook(int bookId)
        {
            var book = await _context.Books.FindAsync(bookId);
            if (book != null)
            {
                book.IsActive = true;
                await _context.SaveChangesAsync();
                await _audit.LogAsync("Restore", "Books", $"Restored book: {book.Title}");
                TempData["BookMsg"] = $"\"{book.Title}\" has been restored.";
            }
            return RedirectToAction("ArchivedBooks");
        }

        [HttpGet]
        public async Task<IActionResult> ArchivedOrders()
        {
            ViewData["Title"] = "Archived Orders";
            ViewBag.Orders = await _context.Orders.Where(o => !o.IsActive).Include(o => o.User).Include(o => o.Items).OrderByDescending(o => o.OrderDate).ToListAsync();
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> RestoreOrder(int orderId)
        {
            var order = await _context.Orders.FindAsync(orderId);
            if (order != null)
            {
                order.IsActive = true;
                await _context.SaveChangesAsync();
                await _audit.LogAsync("Restore", "Orders", $"Restored order #{order.OrderNumber}");
                TempData["OrderMsg"] = $"Order #{order.OrderNumber} has been restored.";
            }
            return RedirectToAction("ArchivedOrders");
        }

        [HttpGet]
        public async Task<IActionResult> ArchivedInvoices()
        {
            ViewData["Title"] = "Archived Invoices";
            ViewBag.Invoices = await _context.Invoices
                .Where(i => !i.IsActive)
                .Include(i => i.Order)
                .ThenInclude(o => o!.User)
                .OrderByDescending(i => i.InvoiceDate)
                .ToListAsync();
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> RestoreInvoice(int invoiceId)
        {
            var invoice = await _context.Invoices.FindAsync(invoiceId);
            if (invoice != null)
            {
                invoice.IsActive = true;
                await _context.SaveChangesAsync();
                await _audit.LogAsync("Restore", "Invoices", $"Restored invoice #{invoice.InvoiceNumber}");
                TempData["InvMsg"] = $"Invoice #{invoice.InvoiceNumber} has been restored.";
            }
            return RedirectToAction("ArchivedInvoices");
        }

        [HttpGet]
        public async Task<IActionResult> ArchivedTickets()
        {
            ViewData["Title"] = "Archived Support Tickets";
            ViewBag.Tickets = await _context.SupportRequests
                .Where(t => !t.IsActive)
                .Include(t => t.User)
                .OrderByDescending(t => t.CreatedDate)
                .ToListAsync();
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> RestoreTicket(int ticketId)
        {
            var ticket = await _context.SupportRequests.FindAsync(ticketId);
            if (ticket != null)
            {
                ticket.IsActive = true;
                await _context.SaveChangesAsync();
                await _audit.LogAsync("Restore", "Support", $"Restored ticket #{ticket.TicketNumber}");
                TempData["TicketMsg"] = $"Ticket #{ticket.TicketNumber} has been restored.";
            }
            return RedirectToAction("ArchivedTickets");
        }

        // ───── Aliases ─────
        [HttpGet]
        public IActionResult Users() => RedirectToAction("Customers");
        [HttpGet]
        public IActionResult Inventory() => RedirectToAction("Books");
        [HttpGet]
        public IActionResult SystemLogs() => RedirectToAction("Dashboard");

        [HttpGet]
        public IActionResult RestoreCenter()
        {
            ViewData["Title"] = "Restore Center";
            ViewBag.Customers = _context.Users.Where(u => !u.IsActive && u.Role == "Customer").OrderByDescending(u => u.CreatedAt).ToList();
            ViewBag.Books = _context.Books.Where(b => !b.IsActive).OrderByDescending(b => b.Id).ToList();
            ViewBag.Orders = _context.Orders.Where(o => !o.IsActive).OrderByDescending(o => o.OrderDate).ToList();
            ViewBag.Invoices = _context.Invoices.Where(i => !i.IsActive).OrderByDescending(i => i.InvoiceDate).ToList();
            ViewBag.Tickets = _context.SupportRequests.Where(t => !t.IsActive).OrderByDescending(t => t.CreatedDate).ToList();
            return View();
        }

        // ───── Inventory Management ─────
        [HttpGet]
        public async Task<IActionResult> InventoryManagement()
        {
            ViewData["Title"] = "Inventory Management";
            var books = await _inventoryReport.GetInventoryDataAsync();
            if (!books.Any())
                TempData["InventoryMsg"] = "No inventory data available. The database view may need to be refreshed.";
            return View(books);
        }

        [HttpGet]
        public async Task<IActionResult> ExportInventoryPdf(DateTime? from, DateTime? to)
        {
            try
            {
                var books = await _inventoryReport.GetInventoryDataAsync(from, to);
                var pdf = _inventoryReport.GeneratePdf(books);
                var fileName = $"BookEase_Inventory_{DateTime.Now:yyyyMMdd}.pdf";
                return File(pdf, "application/pdf", fileName);
            }
            catch (Exception)
            {
                TempData["InventoryMsg"] = "Failed to generate PDF report. Please try again.";
                return RedirectToAction("InventoryManagement");
            }
        }

        [HttpGet]
        public async Task<IActionResult> ExportInventoryExcel(DateTime? from, DateTime? to)
        {
            try
            {
                var books = await _inventoryReport.GetInventoryDataAsync(from, to);
                var excel = _inventoryReport.GenerateExcel(books);
                var rangeLabel = $"{(from.HasValue ? from.Value.ToString("yyyy-MM-dd") : "All")} to {(to.HasValue ? to.Value.ToString("yyyy-MM-dd") : "All")}";
                await _audit.LogAsync("Generate Report", "Security", $"Admin generated inventory report for {rangeLabel}");
                var fileName = $"BookEase_Inventory_{DateTime.Now:yyyyMMdd}.xlsx";
                return File(excel, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
            }
            catch (Exception)
            {
                TempData["InventoryMsg"] = "Failed to generate Excel report. Please try again.";
                return RedirectToAction("InventoryManagement");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateInventoryItem(int bookId, decimal? price, int? quantity)
        {
            var book = await _context.Books.FirstOrDefaultAsync(b => b.Id == bookId && b.IsActive);
            if (book == null)
            {
                TempData["InventoryMsg"] = "Book not found.";
                return RedirectToAction("InventoryManagement");
            }

            var oldPrice = book.Price;
            var oldStock = book.Stock;
            var inventory = await _context.Inventory.FirstOrDefaultAsync(i => i.BookId == bookId);

            if (price.HasValue)
            {
                if (price.Value < 0)
                {
                    TempData["InventoryMsg"] = "Price cannot be negative.";
                    return RedirectToAction("InventoryManagement");
                }
                book.Price = price.Value;
            }

            if (quantity.HasValue)
            {
                if (quantity.Value < 0)
                {
                    TempData["InventoryMsg"] = "Quantity cannot be negative.";
                    return RedirectToAction("InventoryManagement");
                }
                book.Stock = quantity.Value;
                if (inventory == null)
                {
                    inventory = new Inventory
                    {
                        BookId = bookId,
                        Quantity = quantity.Value,
                        LowStockThreshold = 5,
                        LastUpdated = DateTime.UtcNow
                    };
                    _context.Inventory.Add(inventory);
                }
                else
                {
                    inventory.Quantity = quantity.Value;
                    inventory.LastUpdated = DateTime.UtcNow;
                }
            }

            await _context.SaveChangesAsync();
            await _audit.LogAsync(
                "Update",
                "Inventory",
                $"Admin updated inventory item \"{book.Title}\" (ID: {book.Id}) from Price={oldPrice:N2}, Qty={oldStock} to Price={book.Price:N2}, Qty={book.Stock}.");

            TempData["InventoryMsg"] = $"Updated \"{book.Title}\" successfully.";
            return RedirectToAction("InventoryManagement");
        }
    }
}
