using BookEase.Data;
using BookEase.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookEase.Controllers
{
    [Authorize(Roles = "Staff,SuperAdmin")]
    public class StaffController : Controller
    {
        private readonly ApplicationDbContext _context;

        public StaffController(ApplicationDbContext context)
        {
            _context = context;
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

            var notifications = new List<object>();

            if (pendingOrders > 0)
                notifications.Add(new { icon = "order", message = $"{pendingOrders} pending order(s) awaiting review", type = "warning", link = "/Staff/Orders" });
            if (processingOrders > 0)
                notifications.Add(new { icon = "order", message = $"{processingOrders} order(s) being processed", type = "info", link = "/Staff/Orders" });
            if (openTickets > 0)
                notifications.Add(new { icon = "ticket", message = $"{openTickets} open support ticket(s)", type = "danger", link = "/Staff/SupportTickets" });

            var totalCount = pendingOrders + openTickets;

            return Json(new { count = totalCount, notifications });
        }

        // ───── Dashboard ─────
        [HttpGet]
        public async Task<IActionResult> Dashboard()
        {
            ViewData["Title"] = "Staff Dashboard";
            ViewBag.OpenTickets = await _context.SupportRequests.CountAsync(t => t.Status == "Open");
            ViewBag.InProgressTickets = await _context.SupportRequests.CountAsync(t => t.Status == "In Progress");
            var monthStart = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1);
            ViewBag.ResolvedThisMonth = await _context.SupportRequests.CountAsync(t => t.Status == "Resolved" && t.ResolvedDate >= monthStart);
            ViewBag.TotalOrders = await _context.Orders.CountAsync();
            ViewBag.PendingOrders = await _context.Orders.CountAsync(o => o.ShippingStatus == "Pending" || o.ShippingStatus == "Processing");

            ViewBag.RecentTickets = await _context.SupportRequests
                .Include(t => t.User)
                .OrderByDescending(t => t.CreatedDate)
                .Take(5)
                .ToListAsync();

            var today = DateTime.UtcNow.Date;
            ViewBag.HandledToday = await _context.SupportRequests.CountAsync(t => t.ResolvedDate >= today);
            var weekStart = today.AddDays(-(int)today.DayOfWeek);
            ViewBag.EscalatedThisWeek = await _context.SupportRequests.CountAsync(t => t.Priority == "Urgent" && t.CreatedDate >= weekStart);

            var resolved = await _context.SupportRequests.Where(t => t.Status == "Resolved" && t.ResolvedDate != null).Select(t => EF.Functions.DateDiffDay(t.CreatedDate, t.ResolvedDate!.Value)).ToListAsync();
            ViewBag.AvgResolutionDays = resolved.Count > 0 ? Math.Round(resolved.Average(), 1).ToString("0.0") : "N/A";

            var totalResolved = await _context.SupportRequests.CountAsync(t => t.Status == "Resolved");
            var totalAll = await _context.SupportRequests.CountAsync();
            ViewBag.Satisfaction = totalAll > 0 ? Math.Round((double)totalResolved / totalAll * 100) + "%" : "N/A";

            return View();
        }

        // ───── Support Tickets ─────
        [HttpGet]
        public async Task<IActionResult> SupportTickets()
        {
            ViewData["Title"] = "Support Tickets";
            ViewBag.Tickets = await _context.SupportRequests.Include(t => t.User).Include(t => t.Order).OrderByDescending(t => t.CreatedDate).ToListAsync();
            ViewBag.OpenCount = await _context.SupportRequests.CountAsync(t => t.Status == "Open");
            ViewBag.InProgressCount = await _context.SupportRequests.CountAsync(t => t.Status == "In Progress");
            ViewBag.ResolvedCount = await _context.SupportRequests.CountAsync(t => t.Status == "Resolved");
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> TicketDetails(int id)
        {
            ViewData["Title"] = "Ticket Details";
            var ticket = await _context.SupportRequests
                .Include(t => t.User)
                .Include(t => t.Replies.OrderBy(r => r.CreatedDate))
                .FirstOrDefaultAsync(t => t.Id == id);
            ViewBag.Ticket = ticket;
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
            }
            return RedirectToAction("SupportTickets");
        }

        [HttpPost]
        public async Task<IActionResult> ReplyTicket(int ticketId, string message)
        {
            var ticket = await _context.SupportRequests.FindAsync(ticketId);
            if (ticket != null)
            {
                _context.TicketReplies.Add(new TicketReply
                {
                    TicketId = ticketId,
                    Author = User.Identity?.Name ?? "Staff",
                    AuthorRole = "Staff",
                    Message = message ?? "",
                    CreatedDate = DateTime.UtcNow
                });
                await _context.SaveChangesAsync();
            }
            return RedirectToAction("TicketDetails", new { id = ticketId });
        }

        // ───── Customer Accounts ─────
        [HttpGet]
        public async Task<IActionResult> Customers()
        {
            ViewData["Title"] = "Customer Accounts";
            ViewBag.Customers = await _context.Users.Where(u => u.Role == "Customer").OrderByDescending(u => u.CreatedAt).ToListAsync();
            return View();
        }

        // ───── Orders (with status management) ─────
        [HttpGet]
        public async Task<IActionResult> Orders()
        {
            ViewData["Title"] = "Order Inquiry";
            ViewBag.Orders = await _context.Orders
                .Include(o => o.User)
                .Include(o => o.Items)
                .Include(o => o.Payments)
                .OrderByDescending(o => o.OrderDate)
                .ToListAsync();

            ViewBag.TotalOrders = await _context.Orders.CountAsync();
            ViewBag.PendingOrders = await _context.Orders.CountAsync(o => o.ShippingStatus == "Pending");
            ViewBag.ProcessingOrders = await _context.Orders.CountAsync(o => o.ShippingStatus == "Processing");
            ViewBag.DeliveredOrders = await _context.Orders.CountAsync(o => o.ShippingStatus == "Delivered");
            ViewBag.CancelledOrders = await _context.Orders.CountAsync(o => o.ShippingStatus == "Cancelled");

            return View();
        }

        [HttpPost]
        public async Task<IActionResult> UpdateOrderStatus(int orderId, string? shippingStatus, string? paymentStatus)
        {
            var order = await _context.Orders.FindAsync(orderId);
            if (order != null)
            {
                if (!string.IsNullOrWhiteSpace(shippingStatus)) order.ShippingStatus = shippingStatus;
                if (!string.IsNullOrWhiteSpace(paymentStatus)) order.PaymentStatus = paymentStatus;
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

        // ───── Books (view + update stock) ─────
        [HttpGet]
        public async Task<IActionResult> Books()
        {
            ViewData["Title"] = "Book Management";
            ViewBag.Books = await _context.Books.OrderBy(b => b.Id).ToListAsync();
            return View();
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

        // ───── Invoices ─────
        [HttpGet]
        public async Task<IActionResult> Invoices()
        {
            ViewData["Title"] = "Invoice Inquiry";
            ViewBag.Invoices = await _context.Invoices.Include(i => i.Order).ThenInclude(o => o!.User).OrderByDescending(i => i.InvoiceDate).ToListAsync();
            return View();
        }

        // ───── Reports ─────
        [HttpGet]
        public IActionResult Reports()
        {
            ViewData["Title"] = "Reports";
            return View();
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
                if (user != null) { ViewBag.StaffName = user.FullName; ViewBag.StaffEmail = user.Email; }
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
                if (user != null && !string.IsNullOrWhiteSpace(fullName)) { user.FullName = fullName; await _context.SaveChangesAsync(); }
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

        // ───── Aliases ─────
        [HttpGet]
        public IActionResult Inventory() => RedirectToAction("Books");
    }
}
