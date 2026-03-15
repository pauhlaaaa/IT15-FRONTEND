using BookEase.Data;
using BookEase.Models;
using BookEase.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace BookEase.Controllers
{
    [Authorize(Roles = "Staff,SuperAdmin")]
    public class StaffController : Controller
    {
        private const int BookDescriptionMaxLength = 500;
        private readonly ApplicationDbContext _context;
        private readonly ErpIntegrationService _erpIntegration;
        private readonly AuditLogService _audit;
        private readonly ModuleAccessService _moduleAccess;

        public StaffController(ApplicationDbContext context, ErpIntegrationService erpIntegration, AuditLogService audit, ModuleAccessService moduleAccess)
        {
            _context = context;
            _erpIntegration = erpIntegration;
            _audit = audit;
            _moduleAccess = moduleAccess;
        }

        public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            var role = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value ?? "Staff";
            if (!string.Equals(role, "SuperAdmin", StringComparison.OrdinalIgnoreCase))
            {
                var action = context.RouteData.Values["action"]?.ToString() ?? string.Empty;
                var module = ResolveModuleForAction(action);
                if (module != null && !await _moduleAccess.IsModuleEnabledAsync("Staff", module))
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
            "Customers" or "Profile" or "UpdateProfile" or "UpdatePassword" => ModuleAccessService.AccountManagement,
            "Orders" or "UpdateOrderStatus" or "CancelOrder" or "ArchiveOrder" or "LookupInventoryStock" or "UpdateInventoryFromLookup" => ModuleAccessService.OrderAndBillingInquiry,
            "SupportTickets" or "TicketDetails" or "UpdateTicketStatus" or "ReplyTicket" or "ArchiveSupportTicket" or "RestoreSupportTicket" or "ArchivedSupportTickets" => ModuleAccessService.SupportRequests,
            "Reports" or "StaffInventory" => ModuleAccessService.SelfServiceReports,
            "Invoices" or "MarkCancellationViewed" or "MarkDamageClaimViewed" or "ApproveCancellation" or "RejectCancellation" or "SetReturnAuthorized" or "ApproveDamageRefund" or "ArchiveInvoice" or "ArchivedInvoices" or "RestoreInvoice" => ModuleAccessService.BillingAndInvoiceManagement,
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

        private async Task<string> GetStaffDisplayNameAsync()
        {
            var userId = GetUserId();
            if (userId.HasValue)
            {
                var userById = await _context.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId.Value);
                if (!string.IsNullOrWhiteSpace(userById?.FullName))
                    return userById.FullName.Trim();
            }

            var email = User.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value
                        ?? User.FindFirst("Email")?.Value;
            if (!string.IsNullOrWhiteSpace(email))
            {
                var normalized = email.Trim().ToLowerInvariant();
                var userByEmail = await _context.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Email.ToLower() == normalized);
                if (!string.IsNullOrWhiteSpace(userByEmail?.FullName))
                    return userByEmail.FullName.Trim();
            }

            return "Unknown";
        }

        // ───── Notification API ─────
        [HttpGet]
        public async Task<IActionResult> GetNotifications()
        {
            var pendingOrders = await _context.Orders.Where(o => o.IsActive).CountAsync(o => o.ShippingStatus == "Pending");
            var processingOrders = await _context.Orders.Where(o => o.IsActive).CountAsync(o => o.ShippingStatus == "Processing");
            var openTickets = await _context.SupportRequests.Where(t => t.IsActive).CountAsync(t => t.Status == "Pending" && !t.IsViewed);
            var cancellationRequests = await _context.Orders.Where(o => o.IsActive).CountAsync(o => o.ShippingStatus == "Cancellation Requested");
            var damageClaims = await _context.SupportRequests.Where(t => t.IsActive).CountAsync(t => t.Subject.StartsWith("Damaged Goods Claim") && !t.IsViewed && (t.Status == "Pending" || t.Status == "In Review" || t.Status == "Return Authorized"));

            var notifications = new List<object>();

            if (pendingOrders > 0)
                notifications.Add(new { icon = "order", message = $"{pendingOrders} pending order(s) awaiting review", type = "warning", link = "/Staff/Orders" });
            if (processingOrders > 0)
                notifications.Add(new { icon = "order", message = $"{processingOrders} order(s) being processed", type = "info", link = "/Staff/Orders" });
            if (cancellationRequests > 0)
                notifications.Add(new { icon = "ticket", message = $"{cancellationRequests} order cancellation request(s) awaiting approval", type = "danger", link = "/Staff/Invoices" });
            if (damageClaims > 0)
                notifications.Add(new { icon = "ticket", message = $"{damageClaims} damaged goods claim(s) awaiting action", type = "warning", link = "/Staff/Invoices" });
            if (openTickets > 0)
                notifications.Add(new { icon = "ticket", message = $"{openTickets} open support ticket(s)", type = "danger", link = "/Staff/SupportTickets" });

            var totalCount = pendingOrders + openTickets + cancellationRequests + damageClaims;

            return Json(new { count = totalCount, notifications });
        }

        // ───── Dashboard ─────
        [HttpGet]
        public async Task<IActionResult> Dashboard()
        {
            ViewData["Title"] = "Staff Dashboard";
            ViewBag.OpenTickets = await _context.SupportRequests.Where(t => t.IsActive).CountAsync(t => t.Status == "Pending");
            ViewBag.InProgressTickets = await _context.SupportRequests.Where(t => t.IsActive).CountAsync(t => t.Status == "Replied" || t.Status == "In Review");
            var monthStart = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1);
            ViewBag.ResolvedThisMonth = await _context.SupportRequests.Where(t => t.IsActive).CountAsync(t => t.Status == "Closed" && t.ResolvedDate >= monthStart);
            ViewBag.TotalOrders = await _context.Orders.Where(o => o.IsActive).CountAsync();
            ViewBag.PendingOrders = await _context.Orders.Where(o => o.IsActive).CountAsync(o => o.ShippingStatus == "Pending");
            ViewBag.ProcessingOrders = await _context.Orders.Where(o => o.IsActive).CountAsync(o => o.ShippingStatus == "Processing");
            ViewBag.ShippedOrders = await _context.Orders.Where(o => o.IsActive).CountAsync(o => o.ShippingStatus == "Shipped");
            ViewBag.DeliveredOrders = await _context.Orders.Where(o => o.IsActive).CountAsync(o => o.ShippingStatus == "Delivered");

            ViewBag.RecentOrders = await _context.Orders.Where(o => o.IsActive)
                .Include(o => o.User)
                .Include(o => o.Items)
                .OrderByDescending(o => o.OrderDate)
                .Take(5)
                .ToListAsync();

            ViewBag.RecentTickets = await _context.SupportRequests.Where(t => t.IsActive)
                .Include(t => t.User)
                .OrderByDescending(t => t.CreatedDate)
                .Take(5)
                .ToListAsync();

            var today = DateTime.UtcNow.Date;
            ViewBag.HandledToday = await _context.SupportRequests.Where(t => t.IsActive).CountAsync(t => t.Status == "Replied" && t.ResolvedDate >= today);
            var weekStart = today.AddDays(-(int)today.DayOfWeek);
            ViewBag.EscalatedThisWeek = await _context.SupportRequests.Where(t => t.IsActive).CountAsync(t => t.Priority == "Urgent" && t.CreatedDate >= weekStart);

            var resolved = await _context.SupportRequests.Where(t => t.IsActive && t.Status == "Closed" && t.ResolvedDate != null).Select(t => EF.Functions.DateDiffDay(t.CreatedDate, t.ResolvedDate!.Value)).ToListAsync();
            ViewBag.AvgResolutionDays = resolved.Count > 0 ? Math.Round(resolved.Average(), 1).ToString("0.0") : "N/A";

            var totalResolved = await _context.SupportRequests.Where(t => t.IsActive).CountAsync(t => t.Status == "Replied" || t.Status == "Closed");
            var totalAll = await _context.SupportRequests.Where(t => t.IsActive).CountAsync();
            ViewBag.Satisfaction = totalAll > 0 ? Math.Round((double)totalResolved / totalAll * 100) + "%" : "N/A";

            return View();
        }

        // ───── Support Tickets ─────
        [HttpGet]
        public async Task<IActionResult> SupportTickets()
        {
            ViewData["Title"] = "Support Tickets";
            var tickets = await _context.SupportRequests.Where(t => t.IsActive).Include(t => t.User).Include(t => t.Order).OrderByDescending(t => t.CreatedDate).ToListAsync();
            var orderIds = tickets.Where(t => t.OrderId.HasValue).Select(t => t.OrderId!.Value).Distinct().ToList();
            var invoiceByOrderId = orderIds.Any()
                ? await _context.Invoices
                    .Where(i => i.IsActive && orderIds.Contains(i.OrderId))
                    .GroupBy(i => i.OrderId)
                    .Select(g => g.OrderByDescending(x => x.InvoiceDate).First())
                    .ToDictionaryAsync(i => i.OrderId, i => i.InvoiceNumber)
                : new Dictionary<int, string>();

            ViewBag.Tickets = tickets;
            ViewBag.InvoiceByOrderId = invoiceByOrderId;
            ViewBag.OpenCount = await _context.SupportRequests.Where(t => t.IsActive).CountAsync(t => t.Status == "Pending");
            ViewBag.InProgressCount = await _context.SupportRequests.Where(t => t.IsActive).CountAsync(t => t.Status == "Replied" || t.Status == "In Review");
            ViewBag.ResolvedCount = await _context.SupportRequests.Where(t => t.IsActive).CountAsync(t => t.Status == "Closed");
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> TicketDetails(int id)
        {
            ViewData["Title"] = "Ticket Details";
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

            if (ticket?.OrderId is int orderId)
            {
                ViewBag.LinkedInvoiceNumber = await _context.Invoices
                    .Where(i => i.IsActive && i.OrderId == orderId)
                    .OrderByDescending(i => i.InvoiceDate)
                    .Select(i => i.InvoiceNumber)
                    .FirstOrDefaultAsync();
            }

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
                if (status == "Closed") ticket.ResolvedDate = DateTime.UtcNow;
                await _context.SaveChangesAsync();
                await _audit.LogAsync("Update", "Support", $"Staff updated ticket #{ticket.TicketNumber} to {status}");
            }
            return RedirectToAction("SupportTickets");
        }

        [HttpPost]
        public async Task<IActionResult> ReplyTicket(int ticketId, string message)
        {
            var ticket = await _context.SupportRequests.FindAsync(ticketId);
            if (ticket != null && !string.IsNullOrWhiteSpace(message))
            {
                var trimmedMessage = message.Trim();
                _context.TicketReplies.Add(new TicketReply
                {
                    TicketId = ticketId,
                    Author = User.Identity?.Name ?? "Staff",
                    AuthorRole = "Staff",
                    Message = trimmedMessage,
                    CreatedDate = DateTime.UtcNow
                });
                ticket.StaffReply = trimmedMessage;
                ticket.Status = "Replied";
                ticket.ResolvedDate = DateTime.UtcNow;
                await _context.SaveChangesAsync();
                await _audit.LogAsync("Update", "Support", $"Staff replied to ticket #{ticket.TicketNumber}");
            }
            return RedirectToAction("TicketDetails", new { id = ticketId });
        }

        [HttpPost]
        public async Task<IActionResult> ApproveReturn(int ticketId)
        {
            var ticket = await _context.SupportRequests
                .Include(t => t.Order)
                .FirstOrDefaultAsync(t => t.Id == ticketId);
            if (ticket?.OrderId == null)
            {
                TempData["TicketMsg"] = "No linked order found for this ticket.";
                return RedirectToAction("TicketDetails", new { id = ticketId });
            }

            var success = await _erpIntegration.ApproveReturnAsync(ticket.OrderId.Value, ticketId, "Staff");
            if (success)
            {
                ticket.Status = "In Review";
                ticket.IsViewed = true;
                await _context.SaveChangesAsync();
                TempData["TicketMsg"] = $"Return approved for order #{ticket.Order?.OrderNumber}. Awaiting refund finalization.";
            }
            else
            {
                TempData["TicketMsg"] = "Unable to approve return for this order.";
            }

            return RedirectToAction("TicketDetails", new { id = ticketId });
        }

        // ───── Customer Accounts ─────
        [HttpGet]
        public async Task<IActionResult> Customers()
        {
            ViewData["Title"] = "Customer Accounts";
            ViewBag.Customers = await _context.Users.Where(u => u.IsActive && u.Role == "Customer").OrderByDescending(u => u.CreatedAt).ToListAsync();
            return View();
        }

        // ───── Orders (full management - staff handles order lifecycle) ─────
        [HttpGet]
        public async Task<IActionResult> Orders()
        {
            ViewData["Title"] = "Order Management";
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

            return View();
        }

        [HttpPost]
        public async Task<IActionResult> UpdateOrderStatus(int orderId, string? shippingStatus, string? paymentStatus)
        {
            var order = await _context.Orders.Include(o => o.Items).FirstOrDefaultAsync(o => o.Id == orderId);
            if (order != null)
            {
                if (string.Equals(shippingStatus, "Cancelled", StringComparison.OrdinalIgnoreCase))
                {
                    var cancelled = await _erpIntegration.HandleOrderCancellationAsync(orderId, "Staff");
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
                    await _erpIntegration.ApproveReturnAsync(order.Id, null, "Staff");
                }

                await _audit.LogAsync("Update", "Orders", $"Staff updated order #{order.OrderNumber}: Payment={order.PaymentStatus}, Shipping={order.ShippingStatus}");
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
                var cancelled = await _erpIntegration.HandleOrderCancellationAsync(orderId, "Staff");
                TempData["OrderMsg"] = cancelled
                    ? $"Order #{order.OrderNumber} has been cancelled and inventory restored."
                    : $"Order #{order.OrderNumber} cannot be cancelled after delivery.";
            }
            return RedirectToAction("Orders");
        }

        [HttpPost]
        public async Task<IActionResult> ArchiveOrder(int orderId)
        {
            var order = await _context.Orders.FindAsync(orderId);
            if (order != null)
            {
                var canArchive = string.Equals(order.ShippingStatus, "Delivered", StringComparison.OrdinalIgnoreCase)
                                 || string.Equals(order.ShippingStatus, "Cancelled", StringComparison.OrdinalIgnoreCase)
                                 || string.Equals(order.ShippingStatus, "Returned", StringComparison.OrdinalIgnoreCase);
                if (!canArchive)
                {
                    TempData["OrderMsg"] = $"Order #{order.OrderNumber} can only be archived when status is Delivered, Cancelled, or Returned.";
                    return RedirectToAction("Orders");
                }

                order.IsActive = false;
                await _context.SaveChangesAsync();
                await _audit.LogAsync("Archive", "Orders", $"Staff archived order #{order.OrderNumber}");
                TempData["OrderMsg"] = $"Order #{order.OrderNumber} has been archived.";
            }
            return RedirectToAction("Orders");
        }


        // ───── Books (view + update stock) ─────
        [HttpGet]
        public async Task<IActionResult> Books()
        {
            ViewData["Title"] = "Book Management";
            ViewBag.Books = await _context.Books.Where(b => b.IsActive).OrderBy(b => b.Id).ToListAsync();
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
                await _audit.LogAsync("Update", "Books", $"Staff updated stock for {book.Title} to {stock}");
                TempData["BookMsg"] = $"Stock for \"{book.Title}\" updated to {stock}.";
            }
            return RedirectToAction("Books");
        }

        [HttpGet]
        public async Task<IActionResult> EditBook(int id)
        {
            var book = await _context.Books.FindAsync(id);
            if (book == null) return RedirectToAction("Books");
            ViewData["Title"] = "Edit Book";
            return View(book);
        }

        [HttpPost]
        public async Task<IActionResult> EditBook(int id, string title, string author, string isbn, string? description, decimal price, string? category, int? newStock)
        {
            var book = await _context.Books.FindAsync(id);
            if (book != null)
            {
                book.Title = title;
                book.Author = author;
                book.ISBN = isbn;
                book.Description = NormalizeBookDescription(description);
                book.Price = price;
                book.Category = category ?? book.Category;
                if (newStock.HasValue && newStock.Value >= 0)
                {
                    book.Stock = newStock.Value;
                }
                await _context.SaveChangesAsync();
                await _audit.LogAsync("Update", "Books", $"Staff edited book: {book.Title}");
                var actorEmail = User.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value ?? "unknown";
                await _audit.LogAsync("Update", "Security", $"Book edited in Book Management by Staff ({actorEmail}): {book.Title} (ID: {book.Id})");
                TempData["BookMsg"] = $"Book \"{book.Title}\" has been updated.";
            }
            return RedirectToAction("Books");
        }

        [HttpPost]
        public async Task<IActionResult> ArchiveBook(int bookId)
        {
            var book = await _context.Books.FindAsync(bookId);
            if (book != null)
            {
                book.IsActive = false;
                await _context.SaveChangesAsync();
                await _audit.LogAsync("Archive", "Books", $"Staff archived book: {book.Title}");
                TempData["BookMsg"] = $"Book \"{book.Title}\" has been archived.";
            }
            return RedirectToAction("Books");
        }

        // ───── Restore Center (staff) ─────
        [HttpGet]
        public IActionResult RestoreCenter()
        {
            ViewData["Title"] = "Restore Center";
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> ArchivedBooks()
        {
            ViewData["Title"] = "Archived Books";
            ViewBag.Books = await _context.Books
                .Where(b => !b.IsActive)
                .OrderByDescending(b => b.Id)
                .ToListAsync();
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
                await _audit.LogAsync("Restore", "Books", $"Staff restored book: {book.Title}");
                TempData["BookMsg"] = $"Book \"{book.Title}\" has been restored.";
            }
            return RedirectToAction("ArchivedBooks");
        }

        [HttpGet]
        public async Task<IActionResult> ArchivedOrders()
        {
            ViewData["Title"] = "Archived Orders";
            ViewBag.Orders = await _context.Orders
                .Where(o => !o.IsActive)
                .Include(o => o.User)
                .OrderByDescending(o => o.OrderDate)
                .ToListAsync();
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
                await _audit.LogAsync("Restore", "Orders", $"Staff restored order #{order.OrderNumber}");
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
                await _audit.LogAsync("Restore", "Invoices", $"Staff restored invoice #{invoice.InvoiceNumber}");
                TempData["InvMsg"] = $"Invoice #{invoice.InvoiceNumber} has been restored.";
            }
            return RedirectToAction("ArchivedInvoices");
        }

        // ───── Invoices ─────
        [HttpGet]
        public async Task<IActionResult> Invoices()
        {
            ViewData["Title"] = "Invoice Inquiry";
            var invoices = await _context.Invoices.Where(i => i.IsActive)
                .Include(i => i.Order).ThenInclude(o => o!.User)
                .Include(i => i.Order).ThenInclude(o => o!.Items)
                .OrderByDescending(i => i.InvoiceDate)
                .ToListAsync();

            var orderIds = invoices.Select(i => i.OrderId).Distinct().ToList();
            var damageTickets = orderIds.Any()
                ? await _context.SupportRequests
                    .Where(t => t.IsActive && t.OrderId.HasValue && orderIds.Contains(t.OrderId.Value) && t.Subject.StartsWith("Damaged Goods Claim"))
                    .OrderByDescending(t => t.CreatedDate)
                    .ToListAsync()
                : new List<SupportTicket>();

            ViewBag.Invoices = invoices;
            ViewBag.DamageTicketByOrderId = damageTickets
                .GroupBy(t => t.OrderId!.Value)
                .ToDictionary(g => g.Key, g => g.First());
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> MarkCancellationViewed(int orderId)
        {
            var order = await _context.Orders.FirstOrDefaultAsync(o => o.Id == orderId && o.IsActive);
            if (order == null) return Json(new { success = false });

            if (string.Equals(order.ShippingStatus, "Cancellation Requested", StringComparison.OrdinalIgnoreCase))
            {
                order.ShippingStatus = "In Review";
                await _context.SaveChangesAsync();
                await _audit.LogAsync("Update", "Orders", $"Staff viewed cancellation request for order #{order.OrderNumber}; status set to In Review.");
            }

            return Json(new { success = true });
        }

        [HttpPost]
        public async Task<IActionResult> MarkDamageClaimViewed(int ticketId)
        {
            var ticket = await _context.SupportRequests.FirstOrDefaultAsync(t => t.Id == ticketId && t.IsActive);
            if (ticket == null) return Json(new { success = false });

            ticket.IsViewed = true;
            if (string.Equals(ticket.Status, "Pending", StringComparison.OrdinalIgnoreCase))
            {
                ticket.Status = "In Review";
            }
            await _context.SaveChangesAsync();
            await _audit.LogAsync("Update", "Support", $"Staff viewed damaged goods claim ticket #{ticket.TicketNumber}.");

            return Json(new { success = true, status = ticket.Status });
        }

        [HttpPost]
        public async Task<IActionResult> ApproveCancellation(int orderId)
        {
            var order = await _context.Orders.FirstOrDefaultAsync(o => o.Id == orderId && o.IsActive);
            if (order == null)
            {
                TempData["InvMsg"] = "Order not found.";
                return RedirectToAction("Invoices");
            }

            if (!string.Equals(order.ShippingStatus, "Cancellation Requested", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(order.ShippingStatus, "In Review", StringComparison.OrdinalIgnoreCase))
            {
                TempData["InvMsg"] = $"Order #{order.OrderNumber} is not awaiting cancellation approval.";
                return RedirectToAction("Invoices");
            }

            var ok = await _erpIntegration.HandleOrderCancellationAsync(orderId, "Staff");
            TempData["InvMsg"] = ok
                ? $"Cancellation approved for order #{order.OrderNumber}. Inventory and accounting have been synchronized."
                : $"Unable to approve cancellation for order #{order.OrderNumber}.";
            return RedirectToAction("Invoices");
        }

        [HttpPost]
        public async Task<IActionResult> RejectCancellation(int orderId)
        {
            var order = await _context.Orders.FirstOrDefaultAsync(o => o.Id == orderId && o.IsActive);
            if (order == null)
            {
                TempData["InvMsg"] = "Order not found.";
                return RedirectToAction("Invoices");
            }

            if (!string.Equals(order.ShippingStatus, "Cancellation Requested", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(order.ShippingStatus, "In Review", StringComparison.OrdinalIgnoreCase))
            {
                TempData["InvMsg"] = $"Order #{order.OrderNumber} has no active cancellation request.";
                return RedirectToAction("Invoices");
            }

            order.ShippingStatus = order.ShippedDate.HasValue && !order.DeliveredDate.HasValue
                ? "Shipped"
                : (string.Equals(order.PaymentStatus, "Pending", StringComparison.OrdinalIgnoreCase) ? "Pending" : "Processing");
            await _context.SaveChangesAsync();
            await _audit.LogAsync("Update", "Orders", $"Staff rejected cancellation request for order #{order.OrderNumber}.");
            TempData["InvMsg"] = $"Cancellation request rejected for order #{order.OrderNumber}.";
            return RedirectToAction("Invoices");
        }

        [HttpPost]
        public async Task<IActionResult> SetReturnAuthorized(int ticketId)
        {
            var ticket = await _context.SupportRequests
                .Include(t => t.Order)
                .FirstOrDefaultAsync(t => t.Id == ticketId && t.IsActive);
            if (ticket == null)
            {
                TempData["InvMsg"] = "Damage claim ticket not found.";
                return RedirectToAction("Invoices");
            }

            ticket.IsViewed = true;
            ticket.Status = "Return Authorized";
            await _context.SaveChangesAsync();
            await _audit.LogAsync("Update", "Support", $"Staff marked ticket #{ticket.TicketNumber} as Return Authorized.");
            TempData["InvMsg"] = $"Damage claim for order #{ticket.Order?.OrderNumber} marked as Return Authorized.";
            return RedirectToAction("Invoices");
        }

        [HttpPost]
        public async Task<IActionResult> ApproveDamageRefund(int orderId, int ticketId)
        {
            var order = await _context.Orders.FirstOrDefaultAsync(o => o.Id == orderId && o.IsActive);
            if (order == null)
            {
                TempData["InvMsg"] = "Order not found.";
                return RedirectToAction("Invoices");
            }

            var ticket = await _context.SupportRequests.FirstOrDefaultAsync(t => t.Id == ticketId && t.IsActive);
            if (ticket == null)
            {
                TempData["InvMsg"] = "Damage claim ticket not found.";
                return RedirectToAction("Invoices");
            }

            var ok = await _erpIntegration.ApproveDamageRefundAsync(orderId, ticketId, "Staff");
            TempData["InvMsg"] = ok
                ? $"Damage refund approved for order #{order.OrderNumber}. Items were written off as damaged and refund was issued."
                : $"Unable to approve damage refund for order #{order.OrderNumber}.";
            return RedirectToAction("Invoices");
        }

        [HttpPost]
        public async Task<IActionResult> ArchiveInvoice(int invoiceId)
        {
            var invoice = await _context.Invoices.FirstOrDefaultAsync(i => i.Id == invoiceId && i.IsActive);
            if (invoice == null)
            {
                TempData["InvMsg"] = "Invoice not found.";
                return RedirectToAction("Invoices");
            }

            var canArchive = string.Equals(invoice.InvoiceStatus, "Cancelled", StringComparison.OrdinalIgnoreCase)
                             || string.Equals(invoice.InvoiceStatus, "Refunded", StringComparison.OrdinalIgnoreCase)
                             || string.Equals(invoice.InvoiceStatus, "Voided", StringComparison.OrdinalIgnoreCase);
            if (!canArchive)
            {
                TempData["InvMsg"] = $"Invoice #{invoice.InvoiceNumber} can only be archived when status is Cancelled, Refunded, or Voided.";
                return RedirectToAction("Invoices");
            }

            invoice.IsActive = false;
            await _context.SaveChangesAsync();
            await _audit.LogAsync("Archive", "Invoices", $"Staff archived invoice #{invoice.InvoiceNumber}.");
            TempData["InvMsg"] = $"Invoice #{invoice.InvoiceNumber} archived.";
            return RedirectToAction("Invoices");
        }

        [HttpPost]
        public async Task<IActionResult> ArchiveSupportTicket(int ticketId)
        {
            var ticket = await _context.SupportRequests.FirstOrDefaultAsync(t => t.Id == ticketId && t.IsActive);
            if (ticket == null)
            {
                TempData["TicketMsg"] = "Support ticket not found.";
                return RedirectToAction("SupportTickets");
            }

            var canArchive = string.Equals(ticket.Status, "Resolved", StringComparison.OrdinalIgnoreCase)
                             || string.Equals(ticket.Status, "Closed", StringComparison.OrdinalIgnoreCase);
            if (!canArchive)
            {
                TempData["TicketMsg"] = $"Ticket #{ticket.TicketNumber} can only be archived when status is Resolved or Closed.";
                return RedirectToAction("SupportTickets");
            }

            ticket.IsActive = false;
            await _context.SaveChangesAsync();
            await _audit.LogAsync("Archive", "Support", $"Staff archived ticket #{ticket.TicketNumber}.");
            TempData["TicketMsg"] = $"Ticket #{ticket.TicketNumber} archived.";
            return RedirectToAction("SupportTickets");
        }

        [HttpGet]
        public async Task<IActionResult> ArchivedSupportTickets()
        {
            ViewData["Title"] = "Archived Support Tickets";
            ViewBag.Tickets = await _context.SupportRequests
                .Where(t => !t.IsActive)
                .Include(t => t.User)
                .Include(t => t.Order)
                .OrderByDescending(t => t.CreatedDate)
                .ToListAsync();
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> RestoreSupportTicket(int ticketId)
        {
            var ticket = await _context.SupportRequests.FindAsync(ticketId);
            if (ticket != null)
            {
                ticket.IsActive = true;
                await _context.SaveChangesAsync();
                await _audit.LogAsync("Restore", "Support", $"Staff restored ticket #{ticket.TicketNumber}");
                TempData["TicketMsg"] = $"Ticket #{ticket.TicketNumber} has been restored.";
            }
            return RedirectToAction("ArchivedSupportTickets");
        }

        // ───── Reports ─────
        [HttpGet]
        public async Task<IActionResult> Reports()
        {
            ViewData["Title"] = "Reports";
            var now = DateTime.UtcNow;
            var weekStart = now.Date.AddDays(-(int)now.DayOfWeek);
            var monthStart = new DateTime(now.Year, now.Month, 1);

            ViewBag.TotalTickets = await _context.SupportRequests.Where(t => t.IsActive).CountAsync();
            ViewBag.TicketsThisWeek = await _context.SupportRequests.Where(t => t.IsActive).CountAsync(t => t.CreatedDate >= weekStart);
            ViewBag.TicketsThisMonth = await _context.SupportRequests.Where(t => t.IsActive).CountAsync(t => t.CreatedDate >= monthStart);

            var resolutionDurations = await _context.SupportRequests
                .Where(t => t.IsActive && t.ResolvedDate != null)
                .Select(t => new
                {
                    Days = EF.Functions.DateDiffMinute(t.CreatedDate, t.ResolvedDate!.Value) / (60.0 * 24.0),
                    Hours = EF.Functions.DateDiffMinute(t.CreatedDate, t.ResolvedDate!.Value) / 60.0
                })
                .ToListAsync();

            ViewBag.AvgResolutionDays = resolutionDurations.Count > 0
                ? $"{Math.Round(resolutionDurations.Average(x => x.Days), 1):0.0} days"
                : "N/A";
            ViewBag.FastestResolution = resolutionDurations.Count > 0
                ? $"{Math.Round(resolutionDurations.Min(x => x.Hours), 1):0.0} hrs"
                : "N/A";
            ViewBag.SlowestResolution = resolutionDurations.Count > 0
                ? $"{Math.Round(resolutionDurations.Max(x => x.Days), 1):0.0} days"
                : "N/A";
            ViewBag.WithinSlaPercent = resolutionDurations.Count > 0
                ? (int)Math.Round(resolutionDurations.Count(x => x.Days <= 2.0) * 100.0 / resolutionDurations.Count)
                : 0;

            var openCount = await _context.SupportRequests.Where(t => t.IsActive).CountAsync(t => t.Status == "Pending");
            var inProgressCount = await _context.SupportRequests.Where(t => t.IsActive).CountAsync(t =>
                t.Status == "In Review" || t.Status == "Replied" || t.Status == "Return Authorized");
            var resolvedCount = await _context.SupportRequests.Where(t => t.IsActive).CountAsync(t =>
                t.Status == "Resolved" || t.Status == "Closed");
            var escalatedCount = await _context.SupportRequests.Where(t => t.IsActive).CountAsync(t => t.Priority == "Urgent");

            ViewBag.OpenCount = openCount;
            ViewBag.InProgressCount = inProgressCount;
            ViewBag.ResolvedCount = resolvedCount;
            ViewBag.EscalatedCount = escalatedCount;

            var currentMonth = new DateTime(now.Year, now.Month, 1);
            var reportMonths = Enumerable.Range(0, 6)
                .Select(offset => currentMonth.AddMonths(offset - 5))
                .ToList();
            var reportStart = reportMonths.First();

            var ticketRows = await _context.SupportRequests
                .Where(t => t.IsActive && t.CreatedDate >= reportStart)
                .Select(t => t.CreatedDate)
                .ToListAsync();
            var ticketsByMonth = ticketRows
                .GroupBy(d => new DateTime(d.Year, d.Month, 1))
                .ToDictionary(g => g.Key, g => g.Count());

            ViewBag.TicketChartLabels = reportMonths.Select(m => m.ToString("MMM")).ToList();
            ViewBag.TicketChartData = reportMonths.Select(m => ticketsByMonth.GetValueOrDefault(m, 0)).ToList();

            var paidInvoiceRows = await _context.Invoices
                .Where(i =>
                    i.IsActive &&
                    i.InvoiceStatus == "Issued" &&
                    i.Order != null &&
                    i.Order.PaymentStatus == "Paid" &&
                    i.InvoiceDate >= reportStart)
                .Select(i => new { i.InvoiceDate, i.Amount })
                .ToListAsync();
            var paidSalesByMonth = paidInvoiceRows
                .GroupBy(i => new DateTime(i.InvoiceDate.Year, i.InvoiceDate.Month, 1))
                .ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));

            var monthlySales = reportMonths.Select(m => Math.Round(paidSalesByMonth.GetValueOrDefault(m, 0m), 2)).ToList();
            ViewBag.SalesChartLabels = reportMonths.Select(m => m.ToString("MMM")).ToList();
            ViewBag.SalesChartData = monthlySales;
            ViewBag.TotalPaidSales = monthlySales.Sum();
            ViewBag.PaidSalesThisMonth = monthlySales.LastOrDefault();

            return View();
        }

        [HttpGet]
        public async Task<IActionResult> ExportReportsPdf(DateTime? from, DateTime? to)
        {
            var ticketQuery = _context.SupportRequests.Where(t => t.IsActive).AsQueryable();
            var invoiceQuery = _context.Invoices
                .Where(i => i.IsActive && i.InvoiceStatus == "Issued" && i.Order != null && i.Order.PaymentStatus == "Paid")
                .AsQueryable();

            if (from.HasValue)
            {
                var fromDate = from.Value.Date;
                ticketQuery = ticketQuery.Where(t => t.CreatedDate >= fromDate);
                invoiceQuery = invoiceQuery.Where(i => i.InvoiceDate >= fromDate);
            }

            if (to.HasValue)
            {
                var endExclusive = to.Value.Date.AddDays(1);
                ticketQuery = ticketQuery.Where(t => t.CreatedDate < endExclusive);
                invoiceQuery = invoiceQuery.Where(i => i.InvoiceDate < endExclusive);
            }

            var tickets = await ticketQuery
                .OrderByDescending(t => t.CreatedDate)
                .Take(120)
                .ToListAsync();

            var paidInvoices = await invoiceQuery
                .Select(i => new { i.InvoiceDate, i.Amount })
                .ToListAsync();

            var totalTickets = tickets.Count;
            var openCount = tickets.Count(t => t.Status == "Pending");
            var inProgressCount = tickets.Count(t => t.Status == "In Review" || t.Status == "Replied" || t.Status == "Return Authorized");
            var resolvedCount = tickets.Count(t => t.Status == "Resolved" || t.Status == "Closed");
            var totalSales = paidInvoices.Sum(i => i.Amount);
            var rangeLabel = from.HasValue || to.HasValue
                ? $"{from?.ToString("MMM dd, yyyy") ?? "Start"} to {to?.ToString("MMM dd, yyyy") ?? "Now"}"
                : "All dates";

            QuestPDF.Settings.License = LicenseType.Community;
            var doc = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(32);
                    page.DefaultTextStyle(x => x.FontSize(10));

                    page.Header().Column(col =>
                    {
                        col.Item().Text("Staff Support Report").Bold().FontSize(18).FontColor("#1f2937");
                        col.Item().Text($"Date Range: {rangeLabel}").FontSize(10).FontColor("#6b7280");
                        col.Item().PaddingTop(6).LineHorizontal(1).LineColor("#e5e7eb");
                    });

                    page.Content().Column(col =>
                    {
                        col.Spacing(10);
                        col.Item().Row(row =>
                        {
                            row.RelativeItem().Background("#f8fafc").Border(1).BorderColor("#e2e8f0").Padding(10).Text($"Total Tickets: {totalTickets}").Bold();
                            row.RelativeItem().Background("#fefce8").Border(1).BorderColor("#fde68a").Padding(10).Text($"Open: {openCount}").Bold();
                            row.RelativeItem().Background("#eff6ff").Border(1).BorderColor("#bfdbfe").Padding(10).Text($"In Progress: {inProgressCount}").Bold();
                            row.RelativeItem().Background("#f0fdf4").Border(1).BorderColor("#bbf7d0").Padding(10).Text($"Resolved: {resolvedCount}").Bold();
                        });

                        col.Item().Background("#fff7ed").Border(1).BorderColor("#fed7aa").Padding(10)
                            .Text($"Paid Sales (Issued Invoices): ₱{totalSales:N2}").Bold().FontColor("#9a3412");

                        col.Item().PaddingTop(4).Text("Latest Tickets").Bold().FontSize(12);
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(columns =>
                            {
                                columns.RelativeColumn(1.3f);
                                columns.RelativeColumn(2f);
                                columns.RelativeColumn(1f);
                                columns.RelativeColumn(1f);
                            });

                            table.Header(h =>
                            {
                                h.Cell().Background("#f9fafb").Padding(6).Text("Ticket #").Bold();
                                h.Cell().Background("#f9fafb").Padding(6).Text("Subject").Bold();
                                h.Cell().Background("#f9fafb").Padding(6).Text("Status").Bold();
                                h.Cell().Background("#f9fafb").Padding(6).Text("Created").Bold();
                            });

                            foreach (var t in tickets.Take(40))
                            {
                                table.Cell().Padding(6).Text(t.TicketNumber);
                                table.Cell().Padding(6).Text(t.Subject);
                                table.Cell().Padding(6).Text(t.Status);
                                table.Cell().Padding(6).Text(t.CreatedDate.ToString("MMM dd, yyyy"));
                            }
                        });
                    });
                });
            });

            using var ms = new MemoryStream();
            doc.GeneratePdf(ms);
            return File(ms.ToArray(), "application/pdf", $"BookEase_Staff_Report_{DateTime.Now:yyyyMMdd}.pdf");
        }

        // ───── Staff Inventory (restricted, read-only) ─────
        [HttpGet]
        [Authorize(Roles = "Staff")]
        public async Task<IActionResult> StaffInventory()
        {
            ViewData["Title"] = "Staff Inventory";

            var books = await (
                from i in _context.Inventory
                join b in _context.Books.Where(x => x.IsActive) on i.BookId equals b.Id
                orderby b.Title
                select new InventoryStatusView
                {
                    BookId = b.Id,
                    Title = b.Title,
                    Author = b.Author,
                    ISBN = b.ISBN,
                    Category = b.Category,
                    Price = b.Price,
                    StocksLeft = i.Quantity,
                    ImageUrl = b.ImageUrl,
                    TotalSold = 0,
                    Status = i.Quantity == 0 ? "Out of Stock" : i.Quantity <= i.LowStockThreshold ? "Low Stock" : "In Stock"
                })
                .ToListAsync();

            var staffName = await GetStaffDisplayNameAsync();
            await _audit.LogAsync("Lookup", "Security", $"Staff {staffName} performed an inventory lookup for [Inventory List].");

            return View(books);
        }

        [HttpGet]
        public async Task<IActionResult> LookupInventoryStock(string term)
        {
            var searchTerm = (term ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(searchTerm))
                return Json(new { success = false, message = "Search term is required.", items = Array.Empty<object>() });

            var q = searchTerm.ToLower();
            var matches = await (
                from i in _context.Inventory
                join b in _context.Books.Where(x => x.IsActive) on i.BookId equals b.Id
                where b.Title.ToLower().Contains(q) || (b.ISBN != null && b.ISBN.ToLower().Contains(q))
                orderby b.Title
                select new
                {
                    b.Id,
                    b.Title,
                    b.ISBN,
                    Qty = i.Quantity,
                    Status = i.Quantity == 0 ? "Out of Stock" : "In Stock"
                })
                .Take(20)
                .ToListAsync();

            var staffName = await GetStaffDisplayNameAsync();
            await _audit.LogAsync("Lookup", "Security", $"Staff {staffName} performed an inventory lookup for [{searchTerm}].");

            return Json(new { success = true, term = searchTerm, items = matches });
        }

        [HttpPost]
        public async Task<IActionResult> LogInventoryLookupUsage(string term)
        {
            var searchTerm = string.IsNullOrWhiteSpace(term) ? "Check Stock Modal Opened" : term.Trim();
            var staffName = await GetStaffDisplayNameAsync();
            await _audit.LogAsync("Lookup", "Security", $"Staff {staffName} performed an inventory lookup for [{searchTerm}].");
            return Json(new { success = true });
        }

        [HttpPost]
        public async Task<IActionResult> UpdateInventoryFromLookup(int bookId, int quantity, string? term)
        {
            if (quantity < 0)
                return Json(new { success = false, message = "Quantity cannot be negative." });

            var inventory = await _context.Inventory.Include(i => i.Book).FirstOrDefaultAsync(i => i.BookId == bookId);
            if (inventory == null || inventory.Book == null || !inventory.Book.IsActive)
                return Json(new { success = false, message = "Book inventory not found." });

            inventory.Quantity = quantity;
            inventory.LastUpdated = DateTime.UtcNow;
            inventory.Book.Stock = quantity;
            await _context.SaveChangesAsync();

            var staffName = await GetStaffDisplayNameAsync();
            var searchTerm = string.IsNullOrWhiteSpace(term) ? inventory.Book.Title : term.Trim();
            await _audit.LogAsync("Update", "Security", $"Staff {staffName} performed an inventory lookup for [{searchTerm}] and updated quantity to {quantity}.");

            return Json(new
            {
                success = true,
                qty = inventory.Quantity,
                status = inventory.Quantity == 0 ? "Out of Stock" : "In Stock",
                lastUpdated = inventory.LastUpdated.ToString("yyyy-MM-dd HH:mm:ss")
            });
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
        public IActionResult Inventory() => RedirectToAction("StaffInventory");
    }
}
