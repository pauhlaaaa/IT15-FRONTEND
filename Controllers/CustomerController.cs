using BookEase.Data;
using BookEase.Models;
using BookEase.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using System.IO;

namespace BookEase.Controllers
{
    public class CustomerController : Controller
    {
        private readonly IGoogleBooksService _googleBooksService;
        private readonly ApplicationDbContext _context;
        private readonly AuditLogService _audit;
        private readonly ModuleAccessService _moduleAccess;

        public CustomerController(IGoogleBooksService googleBooksService, ApplicationDbContext context, AuditLogService audit, ModuleAccessService moduleAccess)
        {
            _googleBooksService = googleBooksService;
            _context = context;
            _audit = audit;
            _moduleAccess = moduleAccess;
        }

        public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            var role = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value
                       ?? HttpContext.Session.GetString("UserRole")
                       ?? string.Empty;

            if (string.Equals(role, "Customer", StringComparison.OrdinalIgnoreCase))
            {
                var action = context.RouteData.Values["action"]?.ToString() ?? string.Empty;
                var module = ResolveModuleForAction(action);
                if (module != null && !await _moduleAccess.IsModuleEnabledAsync("Customer", module))
                {
                    TempData["AccessDenied"] = "This module is currently disabled by Super Admin.";
                    context.Result = RedirectToAction("Search");
                    return;
                }
            }

            await next();
        }

        private static string? ResolveModuleForAction(string action) => action switch
        {
            "Account" or "UpdateProfile" or "ChangePassword" or "UpdatePassword" or "Addresses" or "SaveAddress" or "DeleteAddress" => ModuleAccessService.AccountManagement,
            "Orders" or "OrderDetails" or "ConfirmReceived" or "CancelOrder" => ModuleAccessService.OrderAndBillingInquiry,
            "Support" or "TicketChat" or "SubmitTicket" or "CreateTicket" or "ReplyTicket" or "ReportDamage" => ModuleAccessService.SupportRequests,
            "PurchaseReports" => ModuleAccessService.SelfServiceReports,
            "Invoices" or "PaymentHistory" => ModuleAccessService.BillingAndInvoiceManagement,
            _ => null
        };

        private int? GetLoggedInUserId()
        {
            var userIdStr = User.FindFirst("UserId")?.Value;
            if (int.TryParse(userIdStr, out var userId)) return userId;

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
                if (resolvedUserId.HasValue) return resolvedUserId.Value;
            }

            return null;
        }

        private List<CartItem> GetCart()
        {
            var userId = GetLoggedInUserId();
            if (userId.HasValue)
                return _context.CartItems.Where(c => c.UserId == userId.Value).OrderBy(c => c.AddedAt).ToList();
            return new List<CartItem>();
        }

        private static int CalculateTrendPercent(decimal current, decimal previous)
        {
            if (previous == 0m) return current > 0m ? 100 : 0;
            return (int)Math.Round(((current - previous) / previous) * 100m, MidpointRounding.AwayFromZero);
        }

        // ── Account Overview ──
        [HttpGet]
        public async Task<IActionResult> Account(string spendingRange = "12m", DateTime? fromDate = null, DateTime? toDate = null)
        {
            ViewData["Title"] = "Account Overview";
            ViewData["ActiveMenu"] = "overview";

            var userId = GetLoggedInUserId();
            if (userId.HasValue)
            {
                var user = await _context.Users.FindAsync(userId.Value);
                if (user != null)
                {
                    ViewBag.ProfileName = user.FullName;
                    ViewBag.ProfileEmail = user.Email;
                }

                var recentOrders = await _context.Orders
                    .Where(o => o.UserId == userId.Value && o.IsActive)
                    .OrderByDescending(o => o.OrderDate)
                    .Take(5)
                    .Include(o => o.Items)
                    .ToListAsync();
                ViewBag.RecentOrders = recentOrders;

                var recentInvoices = await _context.Invoices
                    .Where(i => i.IsActive && i.Order != null && i.Order.UserId == userId.Value)
                    .Include(i => i.Order)
                    .OrderByDescending(i => i.InvoiceDate)
                    .Take(5)
                    .ToListAsync();
                ViewBag.RecentInvoices = recentInvoices;

                var totalOrders = await _context.Orders
                    .Where(o => o.UserId == userId.Value && o.IsActive)
                    .CountAsync();
                ViewBag.TotalOrders = totalOrders;

                var totalSpent = await _context.Orders
                    .Where(o => o.UserId == userId.Value && o.IsActive && o.PaymentStatus == "Paid")
                    .SumAsync(o => (decimal?)o.TotalAmount) ?? 0m;
                var totalSpentFromPaidInvoices = await _context.Invoices
                    .Where(i => i.IsActive && i.InvoiceStatus == "Issued" && i.Order != null && i.Order.UserId == userId.Value && i.Order.PaymentStatus == "Paid")
                    .SumAsync(i => (decimal?)i.Amount) ?? 0m;
                ViewBag.TotalSpent = totalSpent;
                ViewBag.TotalSpent = totalSpentFromPaidInvoices > 0m ? totalSpentFromPaidInvoices : totalSpent;

                var pendingPayments = await _context.Orders
                    .Where(o => o.UserId == userId.Value && o.IsActive && o.PaymentStatus == "Pending")
                    .CountAsync();
                ViewBag.PendingPayments = pendingPayments;

                var activeTickets = await _context.SupportRequests
                    .Where(t => t.UserId == userId.Value && t.IsActive && (t.Status == "Open" || t.Status == "Pending" || t.Status == "In Progress" || t.Status == "In Review"))
                    .CountAsync();
                ViewBag.ActiveTickets = activeTickets;

                ViewBag.CompletedOrders = await _context.Orders
                    .Where(o => o.UserId == userId.Value && o.IsActive && o.ShippingStatus == "Delivered")
                    .CountAsync();
                ViewBag.ProcessingOrders = await _context.Orders
                    .Where(o => o.UserId == userId.Value && o.IsActive && (o.ShippingStatus == "Pending" || o.ShippingStatus == "Processing" || o.ShippingStatus == "Shipped"))
                    .CountAsync();
                ViewBag.ToPayOrders = await _context.Orders
                    .Where(o => o.UserId == userId.Value && o.IsActive && o.PaymentStatus == "Pending")
                    .CountAsync();
                ViewBag.CancelledOrders = await _context.Orders
                    .Where(o => o.UserId == userId.Value && o.IsActive && o.ShippingStatus == "Cancelled")
                    .CountAsync();

                // Monthly spending series for dashboard chart dropdown.
                var normalizedRange = (spendingRange ?? "12m").Trim().ToLowerInvariant();
                if (normalizedRange != "6m" && normalizedRange != "ytd" && normalizedRange != "custom") normalizedRange = "12m";

                var nowMonthStart = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc);
                DateTime chartStart;
                int chartMonths;
                DateTime? filterFrom = null;
                DateTime? filterToExclusive = null;

                if (normalizedRange == "custom")
                {
                    if (!fromDate.HasValue || !toDate.HasValue || toDate.Value.Date < fromDate.Value.Date)
                    {
                        normalizedRange = "12m";
                        chartStart = nowMonthStart.AddMonths(-11);
                        chartMonths = 12;
                    }
                    else
                    {
                        filterFrom = fromDate.Value.Date;
                        filterToExclusive = toDate.Value.Date.AddDays(1);
                        chartStart = new DateTime(filterFrom.Value.Year, filterFrom.Value.Month, 1, 0, 0, 0, DateTimeKind.Utc);
                        var chartEndMonth = new DateTime(toDate.Value.Year, toDate.Value.Month, 1, 0, 0, 0, DateTimeKind.Utc);
                        chartMonths = ((chartEndMonth.Year - chartStart.Year) * 12) + chartEndMonth.Month - chartStart.Month + 1;
                    }
                }
                else if (normalizedRange == "6m")
                {
                    chartStart = nowMonthStart.AddMonths(-5);
                    chartMonths = 6;
                }
                else if (normalizedRange == "ytd")
                {
                    chartStart = new DateTime(DateTime.UtcNow.Year, 1, 1, 0, 0, 0, DateTimeKind.Utc);
                    chartMonths = DateTime.UtcNow.Month;
                }
                else
                {
                    chartStart = nowMonthStart.AddMonths(-11);
                    chartMonths = 12;
                }

                var monthlyInvoicesQuery = _context.Invoices
                    .Where(i =>
                        i.IsActive &&
                        i.InvoiceStatus == "Issued" &&
                        i.Order != null &&
                        i.Order.UserId == userId.Value &&
                        i.Order.PaymentStatus == "Paid" &&
                        i.InvoiceDate >= chartStart);

                if (filterFrom.HasValue) monthlyInvoicesQuery = monthlyInvoicesQuery.Where(i => i.InvoiceDate >= filterFrom.Value);
                if (filterToExclusive.HasValue) monthlyInvoicesQuery = monthlyInvoicesQuery.Where(i => i.InvoiceDate < filterToExclusive.Value);

                var monthlyRows = await monthlyInvoicesQuery
                    .GroupBy(i => new { i.InvoiceDate.Year, i.InvoiceDate.Month })
                    .Select(g => new { g.Key.Year, g.Key.Month, Amount = g.Sum(x => x.Amount) })
                    .ToListAsync();

                var monthlyMap = monthlyRows.ToDictionary(k => $"{k.Year}-{k.Month}", v => v.Amount);
                var chartLabels = new List<string>();
                var chartData = new List<decimal>();
                for (var i = 0; i < chartMonths; i++)
                {
                    var monthDate = chartStart.AddMonths(i);
                    var key = $"{monthDate.Year}-{monthDate.Month}";
                    chartLabels.Add(monthDate.ToString("MMM"));
                    chartData.Add(monthlyMap.TryGetValue(key, out var amount) ? amount : 0m);
                }
                ViewBag.SpendingRange = normalizedRange;
                ViewBag.SpendingLabels = chartLabels;
                ViewBag.SpendingData = chartData;
                ViewBag.SpendingFromDate = fromDate?.ToString("yyyy-MM-dd");
                ViewBag.SpendingToDate = toDate?.ToString("yyyy-MM-dd");

                // Trend data: current month vs last month
                var now = DateTime.UtcNow;
                var startOfCurrentMonth = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
                var startOfPreviousMonth = startOfCurrentMonth.AddMonths(-1);

                var currentMonthOrders = await _context.Orders
                    .Where(o => o.UserId == userId.Value && o.IsActive && o.OrderDate >= startOfCurrentMonth)
                    .CountAsync();
                var previousMonthOrders = await _context.Orders
                    .Where(o => o.UserId == userId.Value && o.IsActive && o.OrderDate >= startOfPreviousMonth && o.OrderDate < startOfCurrentMonth)
                    .CountAsync();
                ViewBag.TotalOrdersTrendPct = CalculateTrendPercent(currentMonthOrders, previousMonthOrders);

                var currentMonthSpent = await _context.Invoices
                    .Where(i => i.IsActive && i.InvoiceStatus == "Issued" && i.Order != null && i.Order.UserId == userId.Value && i.Order.PaymentStatus == "Paid" && i.InvoiceDate >= startOfCurrentMonth)
                    .SumAsync(i => (decimal?)i.Amount) ?? 0m;
                var previousMonthSpent = await _context.Invoices
                    .Where(i => i.IsActive && i.InvoiceStatus == "Issued" && i.Order != null && i.Order.UserId == userId.Value && i.Order.PaymentStatus == "Paid" && i.InvoiceDate >= startOfPreviousMonth && i.InvoiceDate < startOfCurrentMonth)
                    .SumAsync(i => (decimal?)i.Amount) ?? 0m;
                ViewBag.TotalSpentTrendPct = CalculateTrendPercent(currentMonthSpent, previousMonthSpent);

                var currentMonthPendingPayments = await _context.Orders
                    .Where(o => o.UserId == userId.Value && o.IsActive && o.PaymentStatus == "Pending" && o.OrderDate >= startOfCurrentMonth)
                    .CountAsync();
                var previousMonthPendingPayments = await _context.Orders
                    .Where(o => o.UserId == userId.Value && o.IsActive && o.PaymentStatus == "Pending" && o.OrderDate >= startOfPreviousMonth && o.OrderDate < startOfCurrentMonth)
                    .CountAsync();
                ViewBag.PendingPaymentsTrendPct = CalculateTrendPercent(currentMonthPendingPayments, previousMonthPendingPayments);

                var currentMonthActiveTickets = await _context.SupportRequests
                    .Where(t => t.UserId == userId.Value && t.IsActive && (t.Status == "Open" || t.Status == "Pending" || t.Status == "In Progress" || t.Status == "In Review") && t.CreatedDate >= startOfCurrentMonth)
                    .CountAsync();
                var previousMonthActiveTickets = await _context.SupportRequests
                    .Where(t => t.UserId == userId.Value && t.IsActive && (t.Status == "Open" || t.Status == "Pending" || t.Status == "In Progress" || t.Status == "In Review") && t.CreatedDate >= startOfPreviousMonth && t.CreatedDate < startOfCurrentMonth)
                    .CountAsync();
                ViewBag.ActiveTicketsTrendPct = CalculateTrendPercent(currentMonthActiveTickets, previousMonthActiveTickets);
            }

            ViewBag.ProfileUpdated = TempData["ProfileUpdated"];
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> UpdateProfile(string fullName, string email)
        {
            var userId = GetLoggedInUserId();
            if (userId.HasValue)
            {
                var user = await _context.Users.FindAsync(userId.Value);
                if (user != null)
                {
                    if (!string.IsNullOrWhiteSpace(fullName)) user.FullName = fullName;
                    if (!string.IsNullOrWhiteSpace(email)) user.Email = email;
                    await _context.SaveChangesAsync();
                }
            }
            TempData["ProfileUpdated"] = "true";
            return RedirectToAction("Account");
        }

        // ── Orders (from DB) ──
        [HttpGet]
        public async Task<IActionResult> Orders()
        {
            ViewData["Title"] = "My Orders";
            ViewData["ActiveMenu"] = "orders";

            var userId = GetLoggedInUserId();
            var orders = userId.HasValue
                ? await _context.Orders.Where(o => o.UserId == userId.Value)
                    .OrderByDescending(o => o.OrderDate).Include(o => o.Items).ToListAsync()
                : new List<Order>();

            var orderIds = orders.Select(o => o.Id).ToList();
            var damageOrderIds = orderIds.Any()
                ? await _context.SupportRequests
                    .Where(t => t.IsActive && t.OrderId.HasValue && orderIds.Contains(t.OrderId.Value) && t.Subject.StartsWith("Damaged Goods Claim"))
                    .Select(t => t.OrderId!.Value)
                    .Distinct()
                    .ToListAsync()
                : new List<int>();

            ViewBag.Orders = orders;
            ViewBag.DamageClaimOrderIds = damageOrderIds;
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> OrderDetails(string id)
        {
            ViewData["Title"] = "Order Details";
            ViewData["ActiveMenu"] = "orders";

            var userId = GetLoggedInUserId();
            Order? order = null;

            if (int.TryParse(id, out var orderId) && userId.HasValue)
            {
                order = await _context.Orders
                    .Include(o => o.Items)
                    .Include(o => o.Payments)
                    .Include(o => o.User)
                    .FirstOrDefaultAsync(o => o.Id == orderId && o.UserId == userId.Value);
            }
            else if (!string.IsNullOrEmpty(id) && userId.HasValue)
            {
                order = await _context.Orders
                    .Include(o => o.Items)
                    .Include(o => o.Payments)
                    .Include(o => o.User)
                    .FirstOrDefaultAsync(o => o.OrderNumber == id && o.UserId == userId.Value);
            }

            Invoice? linkedInvoice = null;
            if (order != null)
            {
                linkedInvoice = await _context.Invoices
                    .Where(i => i.IsActive && i.OrderId == order.Id)
                    .OrderByDescending(i => i.InvoiceDate)
                    .FirstOrDefaultAsync();
            }

            ViewBag.Order = order;
            ViewBag.LinkedInvoice = linkedInvoice;
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> ConfirmReceived(int orderId)
        {
            var userId = GetLoggedInUserId();
            if (!userId.HasValue) return RedirectToAction("Orders");

            var order = await _context.Orders
                .FirstOrDefaultAsync(o => o.Id == orderId && o.UserId == userId.Value);

            if (order != null && order.ShippingStatus == "Shipped")
            {
                order.ShippingStatus = "Delivered";
                order.DeliveredDate = DateTime.UtcNow;
                await _context.SaveChangesAsync();
                TempData["OrderMsg"] = $"Order #{order.OrderNumber} confirmed as received!";
            }

            return RedirectToAction("Orders");
        }

        [HttpPost]
        public async Task<IActionResult> CancelOrder(int orderId, string cancellationReason, string? cancellationComment)
        {
            var userId = GetLoggedInUserId();
            if (!userId.HasValue) return RedirectToAction("Orders");

            var order = await _context.Orders
                .FirstOrDefaultAsync(o => o.Id == orderId && o.UserId == userId.Value && o.IsActive);

            if (order == null)
            {
                TempData["OrderMsg"] = "Order not found.";
                return RedirectToAction("Orders");
            }

            if (string.Equals(order.ShippingStatus, "Delivered", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(order.ShippingStatus, "Cancelled", StringComparison.OrdinalIgnoreCase))
            {
                TempData["OrderMsg"] = $"Order #{order.OrderNumber} can no longer be cancelled.";
                return RedirectToAction("Orders");
            }

            if (string.Equals(order.ShippingStatus, "Cancellation Requested", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(order.ShippingStatus, "In Review", StringComparison.OrdinalIgnoreCase))
            {
                TempData["OrderMsg"] = $"Cancellation request for order #{order.OrderNumber} is already pending staff approval.";
                return RedirectToAction("Orders");
            }

            var reason = string.IsNullOrWhiteSpace(cancellationReason) ? "Other" : cancellationReason.Trim();
            var comment = (cancellationComment ?? string.Empty).Trim();
            order.CancellationReason = string.IsNullOrWhiteSpace(comment)
                ? reason
                : $"{reason}||{comment}";
            order.ShippingStatus = "Cancellation Requested";

            await _context.SaveChangesAsync();
            await _audit.LogAsync("Request", "Orders", $"Customer requested cancellation for order #{order.OrderNumber}. Reason: {reason}.");
            TempData["OrderMsg"] = $"Cancellation request for order #{order.OrderNumber} has been submitted for staff approval.";

            return RedirectToAction("Orders");
        }

        // ── Invoices (from DB) ──
        [HttpGet]
        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public async Task<IActionResult> Invoices()
        {
            ViewData["Title"] = "My Invoices";
            ViewData["ActiveMenu"] = "invoices";

            var userId = GetLoggedInUserId();
            var invoices = userId.HasValue
                ? await _context.Invoices
                    .AsNoTracking()
                    .Include(i => i.Order)
                    .Where(i => i.IsActive && i.Order != null && i.Order.UserId == userId.Value)
                    .OrderByDescending(i => i.InvoiceDate).ToListAsync()
                : new List<Invoice>();

            ViewBag.Invoices = invoices;
            return View();
        }

        // ── Payment History (from DB) ──
        [HttpGet]
        public async Task<IActionResult> PaymentHistory()
        {
            ViewData["Title"] = "Payment History";
            ViewData["ActiveMenu"] = "payments";

            var userId = GetLoggedInUserId();
            var payments = userId.HasValue
                ? await _context.Payments
                    .Include(p => p.Order)
                    .Where(p => p.Order != null && p.Order.UserId == userId.Value)
                    .OrderByDescending(p => p.PaymentDate).ToListAsync()
                : new List<Payment>();

            ViewBag.Payments = payments;
            return View();
        }

        // ── Support Tickets (from DB) ──
        [HttpGet]
        public async Task<IActionResult> Support()
        {
            ViewData["Title"] = "Support Tickets";
            ViewData["ActiveMenu"] = "support";

            var userId = GetLoggedInUserId();
            var tickets = userId.HasValue
                ? await _context.SupportRequests
                    .Include(t => t.Order)
                    .Where(t => t.UserId == userId.Value)
                    .OrderByDescending(t => t.CreatedDate).ToListAsync()
                : new List<SupportTicket>();

            var orderIds = tickets.Where(t => t.OrderId.HasValue).Select(t => t.OrderId!.Value).Distinct().ToList();
            var latestInvoiceByOrderId = orderIds.Any()
                ? await _context.Invoices
                    .Where(i => i.IsActive && orderIds.Contains(i.OrderId))
                    .GroupBy(i => i.OrderId)
                    .Select(g => g.OrderByDescending(x => x.InvoiceDate).First())
                    .ToDictionaryAsync(i => i.OrderId, i => i)
                : new Dictionary<int, Invoice>();

            ViewBag.Tickets = tickets;
            ViewBag.InvoiceByOrderId = latestInvoiceByOrderId;
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> TicketChat(string id)
        {
            ViewData["Title"] = "Ticket Conversation";
            ViewData["ActiveMenu"] = "support";

            SupportTicket? ticket = null;
            var userId = GetLoggedInUserId();

            if (int.TryParse(id, out var ticketId) && userId.HasValue)
            {
                ticket = await _context.SupportRequests
                    .Include(t => t.Order)
                    .Include(t => t.Replies.OrderBy(r => r.CreatedDate))
                    .FirstOrDefaultAsync(t => t.Id == ticketId && t.UserId == userId.Value);
            }

            ViewBag.Ticket = ticket;
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> SubmitTicket()
        {
            ViewData["Title"] = "Submit Ticket";
            ViewData["ActiveMenu"] = "support";
            var userId = GetLoggedInUserId();
            ViewBag.Orders = userId.HasValue
                ? await _context.Orders
                    .Where(o => o.UserId == userId.Value && o.IsActive)
                    .OrderByDescending(o => o.OrderDate)
                    .ToListAsync()
                : new List<Order>();
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> CreateTicket(string subject, string description, int? orderId, IFormFile? attachment)
        {
            var userId = GetLoggedInUserId();
            if (!userId.HasValue) return RedirectToAction("Login", "Account");

            if (!orderId.HasValue)
            {
                TempData["TicketError"] = "Please select the related order.";
                return RedirectToAction("SubmitTicket");
            }

            var relatedOrder = await _context.Orders
                .AsNoTracking()
                .FirstOrDefaultAsync(o => o.Id == orderId.Value && o.UserId == userId.Value && o.IsActive);
            if (relatedOrder == null)
            {
                TempData["TicketError"] = "Selected order was not found.";
                return RedirectToAction("SubmitTicket");
            }

            if (attachment == null || attachment.Length == 0)
            {
                TempData["TicketError"] = "Attachment is required.";
                return RedirectToAction("SubmitTicket");
            }

            var ext = Path.GetExtension(attachment.FileName).ToLowerInvariant();
            var allowed = new[] { ".jpg", ".jpeg", ".png", ".pdf", ".webp" };
            if (!allowed.Contains(ext))
            {
                TempData["TicketError"] = "Only JPG, PNG, WEBP, or PDF files are allowed.";
                return RedirectToAction("SubmitTicket");
            }

            if (attachment.Length > 5 * 1024 * 1024)
            {
                TempData["TicketError"] = "Attachment must be under 5MB.";
                return RedirectToAction("SubmitTicket");
            }

            var uploads = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "uploads", "support");
            Directory.CreateDirectory(uploads);
            var fileName = $"ticket-{userId.Value}-{Guid.NewGuid():N}{ext}";
            var filePath = Path.Combine(uploads, fileName);
            using (var stream = new FileStream(filePath, FileMode.Create))
            {
                await attachment.CopyToAsync(stream);
            }
            var publicPath = $"/uploads/support/{fileName}";

            var ticket = new SupportTicket
            {
                UserId = userId.Value,
                OrderId = orderId,
                TicketNumber = $"TKT-{DateTime.UtcNow:yyyyMMdd}-{new Random().Next(1000, 9999)}",
                Subject = subject ?? "",
                Description = description ?? "",
                Status = "Open",
                CreatedDate = DateTime.UtcNow,
                AttachmentPath = publicPath
            };
            _context.SupportRequests.Add(ticket);
            await _context.SaveChangesAsync();

            TempData["TicketMsg"] = "Ticket submitted successfully!";
            return RedirectToAction("Support");
        }

        [HttpPost]
        public async Task<IActionResult> ReportDamage(int orderId, string description, IFormFile? evidencePhoto)
        {
            var userId = GetLoggedInUserId();
            if (!userId.HasValue) return RedirectToAction("Orders");

            var order = await _context.Orders
                .FirstOrDefaultAsync(o => o.Id == orderId && o.UserId == userId.Value && o.IsActive);
            if (order == null)
            {
                TempData["OrderMsg"] = "Order not found.";
                return RedirectToAction("Orders");
            }

            if (!string.Equals(order.ShippingStatus, "Delivered", StringComparison.OrdinalIgnoreCase))
            {
                TempData["OrderMsg"] = "Damage claims are available only for completed orders.";
                return RedirectToAction("Orders");
            }

            if (evidencePhoto == null || evidencePhoto.Length == 0)
            {
                TempData["OrderMsg"] = "Please upload a damage evidence photo.";
                return RedirectToAction("Orders");
            }

            var ext = Path.GetExtension(evidencePhoto.FileName).ToLowerInvariant();
            var allowed = new[] { ".jpg", ".jpeg", ".png", ".webp" };
            if (!allowed.Contains(ext))
            {
                TempData["OrderMsg"] = "Only JPG, PNG, or WEBP images are allowed.";
                return RedirectToAction("Orders");
            }

            var alreadyOpen = await _context.SupportRequests.AnyAsync(t =>
                t.IsActive &&
                t.OrderId == orderId &&
                t.Subject.StartsWith("Damaged Goods Claim") &&
                t.Status != "Closed");
            if (alreadyOpen)
            {
                TempData["OrderMsg"] = $"A damage claim is already in progress for order #{order.OrderNumber}.";
                return RedirectToAction("Orders");
            }

            var uploads = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "uploads", "support");
            Directory.CreateDirectory(uploads);
            var fileName = $"damage-{orderId}-{Guid.NewGuid():N}{ext}";
            var filePath = Path.Combine(uploads, fileName);
            using (var stream = new FileStream(filePath, FileMode.Create))
            {
                await evidencePhoto.CopyToAsync(stream);
            }
            var publicPath = $"/uploads/support/{fileName}";

            var linkedInvoice = await _context.Invoices
                .Where(i => i.IsActive && i.OrderId == orderId)
                .OrderByDescending(i => i.InvoiceDate)
                .FirstOrDefaultAsync();
            var invoiceRef = linkedInvoice?.InvoiceNumber ?? $"INV-{orderId}";
            var cleanDescription = (description ?? string.Empty).Trim();

            var ticket = new SupportTicket
            {
                UserId = userId.Value,
                OrderId = orderId,
                TicketNumber = $"TKT-{DateTime.UtcNow:yyyyMMdd}-{Random.Shared.Next(1000, 9999)}",
                Subject = $"Damaged Goods Claim - {order.OrderNumber}",
                Description = cleanDescription,
                Message = $"{cleanDescription}\nInvoice: {invoiceRef}",
                Status = "Pending",
                Priority = "High",
                AttachmentPath = publicPath,
                CreatedDate = DateTime.UtcNow
            };
            _context.SupportRequests.Add(ticket);
            await _context.SaveChangesAsync();

            await _audit.LogAsync("Create", "Support", $"Customer reported damaged goods for order #{order.OrderNumber}.");
            TempData["OrderMsg"] = $"Damage report submitted for order #{order.OrderNumber}. Staff will review your claim.";
            return RedirectToAction("Orders");
        }

        [HttpPost]
        public async Task<IActionResult> ReplyTicket(int ticketId, string message)
        {
            var userId = GetLoggedInUserId();
            if (!userId.HasValue) return RedirectToAction("Login", "Account");

            var ticket = await _context.SupportRequests
                .FirstOrDefaultAsync(t => t.Id == ticketId && t.UserId == userId.Value);
            if (ticket == null) return RedirectToAction("Support");

            _context.TicketReplies.Add(new TicketReply
            {
                TicketId = ticketId,
                Author = User.Identity?.Name ?? "Customer",
                AuthorRole = "Customer",
                Message = message ?? "",
                CreatedDate = DateTime.UtcNow
            });
            await _context.SaveChangesAsync();

            return RedirectToAction("TicketChat", new { id = ticketId });
        }

        // ── Purchase Reports (from DB) ──
        [HttpGet]
        public async Task<IActionResult> PurchaseReports()
        {
            ViewData["Title"] = "Purchase Reports";
            ViewData["ActiveMenu"] = "reports";

            var userId = GetLoggedInUserId();
            if (userId.HasValue)
            {
                var orders = await _context.Orders
                    .Where(o => o.UserId == userId.Value && o.IsActive)
                    .Include(o => o.Items)
                    .ThenInclude(i => i.Book)
                    .ToListAsync();

                var orderIds = orders.Select(o => o.Id).ToList();
                var totalRefunded = orderIds.Any()
                    ? await _context.Payments
                        .Where(p => p.IsActive && p.PaymentStatus == "Refunded" && orderIds.Contains(p.OrderId))
                        .SumAsync(p => p.Amount)
                    : 0m;

                var grossSpent = orders.Where(o => o.PaymentStatus == "Paid").Sum(o => o.TotalAmount);
                var netSpent = Math.Max(0m, grossSpent - totalRefunded);

                ViewBag.TotalOrders = orders.Count;
                ViewBag.TotalSpent = netSpent;
                ViewBag.TotalBooks = orders.SelectMany(o => o.Items).Sum(i => i.Quantity);
                ViewBag.AverageOrder = orders.Count > 0 ? netSpent / orders.Count : 0m;

                ViewBag.MonthlySpend = orders
                    .GroupBy(o => new { o.OrderDate.Year, o.OrderDate.Month })
                    .OrderByDescending(g => g.Key.Year).ThenByDescending(g => g.Key.Month)
                    .Take(6)
                    .Select(g => new
                    {
                        Month = new DateTime(g.Key.Year, g.Key.Month, 1).ToString("MMMM"),
                        Amount = g.Sum(x => x.TotalAmount)
                    })
                    .ToList();

                ViewBag.CategorySpend = orders
                    .SelectMany(o => o.Items)
                    .GroupBy(i => i.Book?.Category ?? "Others")
                    .Select(g => new { Category = g.Key, Count = g.Sum(x => x.Quantity) })
                    .OrderByDescending(x => x.Count)
                    .Take(6)
                    .ToList();
            }
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> ExportPurchaseReportPdf(DateTime? from, DateTime? to)
        {
            var userId = GetLoggedInUserId();
            if (!userId.HasValue) return RedirectToAction("Login", "Account");

            var ordersQuery = _context.Orders
                .Where(o => o.UserId == userId.Value && o.IsActive)
                .Include(o => o.Items)
                .AsQueryable();

            if (from.HasValue)
                ordersQuery = ordersQuery.Where(o => o.OrderDate >= from.Value.Date);
            if (to.HasValue)
            {
                var endExclusive = to.Value.Date.AddDays(1);
                ordersQuery = ordersQuery.Where(o => o.OrderDate < endExclusive);
            }

            var orders = await ordersQuery
                .OrderByDescending(o => o.OrderDate)
                .ToListAsync();

            var orderIds = orders.Select(o => o.Id).ToList();
            var totalRefunded = orderIds.Any()
                ? await _context.Payments
                    .Where(p => p.IsActive && p.PaymentStatus == "Refunded" && orderIds.Contains(p.OrderId))
                    .SumAsync(p => p.Amount)
                : 0m;

            var grossSpent = orders.Where(o => o.PaymentStatus == "Paid").Sum(o => o.TotalAmount);
            var netSpent = Math.Max(0m, grossSpent - totalRefunded);
            var totalBooks = orders.SelectMany(o => o.Items).Sum(i => i.Quantity);
            var averageOrder = orders.Count > 0 ? netSpent / orders.Count : 0m;
            var rangeLabel = from.HasValue || to.HasValue
                ? $"{from?.ToString("MMM dd, yyyy") ?? "Start"} to {to?.ToString("MMM dd, yyyy") ?? "Now"}"
                : "All dates";

            QuestPDF.Settings.License = LicenseType.Community;
            try
            {
                var doc = Document.Create(container =>
                {
                    container.Page(page =>
                    {
                        page.Size(PageSizes.A4);
                        page.Margin(32);
                        page.DefaultTextStyle(x => x.FontSize(10));

                        page.Header().Column(col =>
                        {
                            col.Item().Text("Customer Purchase Report").Bold().FontSize(18).FontColor("#1f2937");
                            col.Item().Text($"Date Range: {rangeLabel}").FontSize(10).FontColor("#6b7280");
                            col.Item().PaddingTop(6).LineHorizontal(1).LineColor("#e5e7eb");
                        });

                        page.Content().Column(col =>
                        {
                            col.Spacing(10);
                            col.Item().Row(row =>
                            {
                                row.RelativeItem().Background("#f8fafc").Border(1).BorderColor("#e2e8f0").Padding(10).Text($"Total Orders: {orders.Count}").Bold();
                                row.RelativeItem().Background("#f0fdf4").Border(1).BorderColor("#bbf7d0").Padding(10).Text($"Net Spent: PHP {netSpent:N2}").Bold();
                                row.RelativeItem().Background("#fffbeb").Border(1).BorderColor("#fde68a").Padding(10).Text($"Avg. Order: PHP {averageOrder:N2}").Bold();
                                row.RelativeItem().Background("#faf5ff").Border(1).BorderColor("#e9d5ff").Padding(10).Text($"Books Bought: {totalBooks}").Bold();
                            });

                            col.Item().PaddingTop(4).Text("Recent Orders").Bold().FontSize(12);
                            col.Item().Table(table =>
                            {
                                table.ColumnsDefinition(columns =>
                                {
                                    columns.RelativeColumn(1.2f);
                                    columns.RelativeColumn(1.2f);
                                    columns.RelativeColumn(1f);
                                    columns.RelativeColumn(1f);
                                });

                                table.Header(h =>
                                {
                                    h.Cell().Background("#f9fafb").Padding(6).Text("Order #").Bold();
                                    h.Cell().Background("#f9fafb").Padding(6).Text("Date").Bold();
                                    h.Cell().Background("#f9fafb").Padding(6).Text("Payment").Bold();
                                    h.Cell().Background("#f9fafb").Padding(6).AlignRight().Text("Total").Bold();
                                });

                                foreach (var o in orders.Take(50))
                                {
                                    table.Cell().Padding(6).Text(string.IsNullOrWhiteSpace(o.OrderNumber) ? "N/A" : o.OrderNumber);
                                    table.Cell().Padding(6).Text(o.OrderDate.ToString("MMM dd, yyyy"));
                                    table.Cell().Padding(6).Text(string.IsNullOrWhiteSpace(o.PaymentStatus) ? "N/A" : o.PaymentStatus);
                                    table.Cell().Padding(6).AlignRight().Text($"PHP {o.TotalAmount:N2}");
                                }
                            });
                        });
                    });
                });

                using var ms = new MemoryStream();
                doc.GeneratePdf(ms);
                return File(ms.ToArray(), "application/pdf", $"BookEase_Purchase_Report_{DateTime.Now:yyyyMMdd}.pdf");
            }
            catch (Exception ex)
            {
                await _audit.LogAsync("Export Failed", "Reports", $"Customer purchase report export failed: {ex.Message}");
                TempData["ReportError"] = "Unable to export PDF right now. Please try again.";
                return RedirectToAction(nameof(PurchaseReports));
            }
        }

        // ── Change Password (writes to DB) ──
        [HttpGet]
        public IActionResult ChangePassword()
        {
            ViewData["Title"] = "Change Password";
            ViewData["ActiveMenu"] = "password";
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> UpdatePassword(string currentPassword, string newPassword, string confirmPassword)
        {
            var userId = GetLoggedInUserId();
            if (!userId.HasValue) return RedirectToAction("Login", "Account");

            if (string.IsNullOrWhiteSpace(newPassword) || newPassword != confirmPassword)
            {
                TempData["PasswordError"] = "Passwords do not match.";
                return RedirectToAction("ChangePassword");
            }

            var user = await _context.Users.FindAsync(userId.Value);
            if (user != null && BCrypt.Net.BCrypt.Verify(currentPassword, user.PasswordHash))
            {
                user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(newPassword);
                await _context.SaveChangesAsync();
                TempData["PasswordMsg"] = "Password updated successfully!";
            }
            else
            {
                TempData["PasswordError"] = "Current password is incorrect.";
            }
            return RedirectToAction("ChangePassword");
        }

        // ── Addresses (persistent DB storage) ──
        [HttpGet]
        public async Task<IActionResult> Addresses()
        {
            ViewData["Title"] = "Saved Addresses";
            ViewData["ActiveMenu"] = "addresses";

            var userId = GetLoggedInUserId();
            if (!userId.HasValue)
            {
                TempData["AddressMsg"] = "Please log in to manage addresses.";
                return RedirectToAction("Login", "Account", new { returnUrl = "/Customer/Addresses" });
            }

            var addresses = await _context.CustomerAddresses
                .AsNoTracking()
                .Where(a => a.UserId == userId.Value && a.IsActive)
                .OrderByDescending(a => a.IsDefault)
                .ThenByDescending(a => a.UpdatedAt)
                .ToListAsync();

            ViewBag.Addresses = addresses.Select(a =>
            {
                var fullAddress = string.Join(", ", new[]
                {
                    a.AddressLine1,
                    a.AddressLine2,
                    string.Join(" ", new[] { a.City, a.PostalCode }.Where(v => !string.IsNullOrWhiteSpace(v)))
                }.Where(v => !string.IsNullOrWhiteSpace(v)));

                return new Dictionary<string, string>
                {
                    ["id"] = a.Id.ToString(),
                    ["label"] = string.IsNullOrWhiteSpace(a.Label) ? "Address" : a.Label,
                    ["address"] = fullAddress,
                    ["phone"] = a.PhoneNumber ?? string.Empty,
                    ["isDefault"] = a.IsDefault ? "true" : "false"
                };
            }).ToList();

            ViewBag.AddressMsg = TempData["AddressMsg"];
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveAddress(string id, string label, string address, string phone, string isDefault)
        {
            var userId = GetLoggedInUserId();
            if (!userId.HasValue)
                return RedirectToAction("Login", "Account", new { returnUrl = "/Customer/Addresses" });

            var cleanLabel = string.IsNullOrWhiteSpace(label) ? "Address" : label.Trim();
            var cleanAddress = (address ?? string.Empty).Trim();
            var cleanPhone = (phone ?? string.Empty).Trim();
            var makeDefault = string.Equals(isDefault, "true", StringComparison.OrdinalIgnoreCase);

            if (string.IsNullOrWhiteSpace(cleanAddress))
            {
                TempData["AddressMsg"] = "Address is required.";
                return RedirectToAction("Addresses");
            }

            if (makeDefault)
            {
                var activeAddresses = await _context.CustomerAddresses
                    .Where(a => a.UserId == userId.Value && a.IsActive)
                    .ToListAsync();
                foreach (var a in activeAddresses)
                {
                    a.IsDefault = false;
                    a.UpdatedAt = DateTime.UtcNow;
                }
            }

            if (!int.TryParse(id, out var addressId) || addressId <= 0)
            {
                var hasAnyAddress = await _context.CustomerAddresses
                    .AnyAsync(a => a.UserId == userId.Value && a.IsActive);

                var entity = new CustomerAddress
                {
                    UserId = userId.Value,
                    Label = cleanLabel,
                    RecipientName = User.FindFirst(System.Security.Claims.ClaimTypes.Name)?.Value ?? string.Empty,
                    AddressLine1 = cleanAddress,
                    AddressLine2 = string.Empty,
                    City = string.Empty,
                    PostalCode = string.Empty,
                    PhoneNumber = cleanPhone,
                    IsDefault = makeDefault || !hasAnyAddress,
                    IsActive = true,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                };

                _context.CustomerAddresses.Add(entity);
                TempData["AddressMsg"] = "Address added successfully!";
            }
            else
            {
                var entity = await _context.CustomerAddresses
                    .FirstOrDefaultAsync(a => a.Id == addressId && a.UserId == userId.Value && a.IsActive);

                if (entity == null)
                {
                    TempData["AddressMsg"] = "Address not found.";
                    return RedirectToAction("Addresses");
                }

                entity.Label = cleanLabel;
                entity.AddressLine1 = cleanAddress;
                entity.PhoneNumber = cleanPhone;
                entity.IsDefault = makeDefault || entity.IsDefault;
                entity.UpdatedAt = DateTime.UtcNow;
                TempData["AddressMsg"] = "Address updated successfully!";
            }

            await _context.SaveChangesAsync();
            return RedirectToAction("Addresses");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteAddress(string id)
        {
            var userId = GetLoggedInUserId();
            if (!userId.HasValue)
                return RedirectToAction("Login", "Account", new { returnUrl = "/Customer/Addresses" });

            if (!int.TryParse(id, out var addressId) || addressId <= 0)
            {
                TempData["AddressMsg"] = "Address not found.";
                return RedirectToAction("Addresses");
            }

            var entity = await _context.CustomerAddresses
                .FirstOrDefaultAsync(a => a.Id == addressId && a.UserId == userId.Value && a.IsActive);
            if (entity == null)
            {
                TempData["AddressMsg"] = "Address not found.";
                return RedirectToAction("Addresses");
            }

            var removedWasDefault = entity.IsDefault;
            entity.IsActive = false;
            entity.IsDefault = false;
            entity.UpdatedAt = DateTime.UtcNow;

            if (removedWasDefault)
            {
                var nextDefault = await _context.CustomerAddresses
                    .Where(a => a.UserId == userId.Value && a.IsActive && a.Id != entity.Id)
                    .OrderByDescending(a => a.UpdatedAt)
                    .FirstOrDefaultAsync();
                if (nextDefault != null)
                {
                    nextDefault.IsDefault = true;
                    nextDefault.UpdatedAt = DateTime.UtcNow;
                }
            }

            await _context.SaveChangesAsync();
            TempData["AddressMsg"] = "Address deleted.";
            return RedirectToAction("Addresses");
        }

        // ── Google Books ──
        [HttpGet]
        public async Task<IActionResult> BookDetails(string id)
        {
            ViewData["Title"] = "Book Details";
            ViewBag.BookId = id ?? "BK-001";
            ViewBag.IsAvailable = true;
            ViewBag.BookStock = 0;
            ViewBag.BookPrice = 0m;

            // Prefer local catalog books when route id is numeric.
            if (int.TryParse(id, out var localId))
            {
                var localBook = await _context.Books
                    .AsNoTracking()
                    .FirstOrDefaultAsync(b => b.Id == localId && b.IsActive);

                if (localBook != null)
                {
                    ViewBag.BookTitle = localBook.Title;
                    ViewBag.BookAuthors = localBook.Author;
                    ViewBag.BookDescription = string.IsNullOrWhiteSpace(localBook.Description) ? "No description available." : localBook.Description;
                    ViewBag.BookThumbnail = localBook.ImageUrl ?? "";
                    ViewBag.BookPublishedDate = localBook.PublishedDate.ToString("yyyy-MM-dd");
                    ViewBag.BookCategory = string.IsNullOrWhiteSpace(localBook.Category) ? "General" : localBook.Category;
                    ViewBag.BookPageCount = 0;
                    ViewBag.BookPublisher = "BookEase Catalog";
                    ViewBag.IsGoogleBook = false;
                    ViewBag.BookStock = localBook.Stock;
                    ViewBag.BookPrice = localBook.Price;
                    ViewBag.IsAvailable = localBook.Stock > 0;
                    return View();
                }
            }

            if (!string.IsNullOrWhiteSpace(id) && id != "BK-001")
            {
                try
                {
                    var httpClient = new HttpClient();
                    var response = await httpClient.GetAsync($"https://www.googleapis.com/books/v1/volumes/{id}");
                    if (response.IsSuccessStatusCode)
                    {
                        var json = await response.Content.ReadAsStringAsync();
                        var item = System.Text.Json.JsonSerializer.Deserialize<GoogleBooksApiItem>(json, new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                        if (item?.VolumeInfo != null)
                        {
                            var vol = item.VolumeInfo;
                            var thumb = vol.ImageLinks?.Thumbnail ?? vol.ImageLinks?.SmallThumbnail ?? "";
                            if (thumb.StartsWith("http://")) thumb = "https://" + thumb[7..];

                            ViewBag.BookTitle = vol.Title ?? "Untitled";
                            ViewBag.BookAuthors = vol.Authors != null ? string.Join(", ", vol.Authors) : "Unknown Author";
                            ViewBag.BookDescription = vol.Description ?? "No description available.";
                            ViewBag.BookThumbnail = thumb;
                            ViewBag.BookPublishedDate = vol.PublishedDate ?? "Unknown";
                            ViewBag.BookCategory = vol.Categories?.FirstOrDefault() ?? "General";
                            ViewBag.BookPageCount = vol.PageCount;
                            ViewBag.BookPublisher = vol.Publisher ?? "Unknown Publisher";
                            ViewBag.BookInfoLink = vol.InfoLink ?? "";
                            ViewBag.IsGoogleBook = true;
                            ViewBag.IsAvailable = true;
                        }
                    }
                }
                catch { }
            }
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> Checkout()
        {
            var userId = GetLoggedInUserId();
            if (!userId.HasValue)
            {
                return RedirectToAction("Login", "Account", new { returnUrl = "/Customer/Checkout" });
            }

            var cartItems = await _context.CartItems
                .Where(c => c.UserId == userId.Value)
                .OrderBy(c => c.AddedAt)
                .ToListAsync();

            if (!cartItems.Any())
            {
                TempData["CartMsg"] = "Your cart is empty. Please add items before checkout.";
                return RedirectToAction("Index", "Cart");
            }

            var bookIds = cartItems
                .Where(c => c.BookId.HasValue)
                .Select(c => c.BookId!.Value)
                .Distinct()
                .ToList();

            if (bookIds.Any())
            {
                var books = await _context.Books
                    .Where(b => bookIds.Contains(b.Id))
                    .ToDictionaryAsync(b => b.Id);

                var unavailable = cartItems.Where(c =>
                {
                    if (!c.BookId.HasValue) return false;
                    if (!books.TryGetValue(c.BookId.Value, out var b)) return true;
                    return !b.IsActive || b.Stock <= 0 || b.Stock < c.Quantity;
                }).ToList();

                if (unavailable.Any())
                {
                    _context.CartItems.RemoveRange(unavailable);
                    await _context.SaveChangesAsync();
                    TempData["CartMsg"] = "Some items were out of stock and removed from your cart. Please review your cart before checkout.";
                    return RedirectToAction("Index", "Cart");
                }
            }

            var user = await _context.Users
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == userId.Value);

            var selectedAddress = await _context.CustomerAddresses
                .AsNoTracking()
                .Where(a => a.UserId == userId.Value && a.IsActive)
                .OrderByDescending(a => a.IsDefault)
                .ThenByDescending(a => a.UpdatedAt)
                .FirstOrDefaultAsync();

            if (selectedAddress != null)
            {
                var fullAddress = string.Join(", ", new[]
                {
                    selectedAddress.AddressLine1,
                    selectedAddress.AddressLine2,
                    string.Join(" ", new[] { selectedAddress.City, selectedAddress.PostalCode }.Where(v => !string.IsNullOrWhiteSpace(v)))
                }.Where(v => !string.IsNullOrWhiteSpace(v)));

                HttpContext.Session.SetString("DeliveryName", selectedAddress.RecipientName ?? (user?.FullName ?? string.Empty));
                HttpContext.Session.SetString("DeliveryEmail", user?.Email ?? string.Empty);
                HttpContext.Session.SetString("DeliveryAddress", fullAddress);
                HttpContext.Session.SetString("DeliveryAddressLine1", selectedAddress.AddressLine1 ?? string.Empty);
                HttpContext.Session.SetString("DeliveryAddressLine2", selectedAddress.AddressLine2 ?? string.Empty);
                HttpContext.Session.SetString("DeliveryCity", selectedAddress.City ?? string.Empty);
                HttpContext.Session.SetString("DeliveryPostalCode", selectedAddress.PostalCode ?? string.Empty);
                HttpContext.Session.SetString("DeliveryPhone", selectedAddress.PhoneNumber ?? string.Empty);
            }

            ViewData["IsLoggedIn"] = true;
            ViewBag.CartItems = cartItems;
            ViewBag.ProfileName = user?.FullName ?? string.Empty;
            ViewBag.ProfileEmail = user?.Email ?? string.Empty;
            return View();
        }

        [HttpGet]
        public IActionResult OrderConfirmation()
        {
            if (HttpContext.Session.GetString("IsLoggedIn") != "true")
                return RedirectToAction("Login", "Account", new { returnUrl = "/Customer/Checkout" });
            ViewData["Title"] = "Order Confirmed";
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> Search(string q, string category)
        {
            ViewData["Title"] = "Search Results";
            ViewBag.Query = q ?? ""; ViewBag.Category = category ?? "";

            var defaultQueries = new[] {
                "Noli Me Tangere Jose Rizal", "El Filibusterismo Jose Rizal",
                "The Little Prince Antoine de Saint-Exupery", "The Alchemist Paulo Coelho",
                "Florante at Laura Francisco Balagtas", "Atomic Habits James Clear",
                "Rich Dad Poor Dad Robert Kiyosaki", "Think and Grow Rich Napoleon Hill",
                "Sapiens Yuval Noah Harari", "Introduction to Algorithms Thomas Cormen",
                "The Art of War Sun Tzu", "How to Win Friends Dale Carnegie"
            };

            var books = new List<GoogleBookResult>();
            if (!string.IsNullOrWhiteSpace(q))
                books = await _googleBooksService.SearchBooksAsync(q, 20);
            else if (!string.IsNullOrWhiteSpace(category))
                books = await _googleBooksService.SearchBooksAsync($"subject:{category}", 20);
            else
            {
                foreach (var bookQuery in defaultQueries)
                {
                    var results = await _googleBooksService.SearchBooksAsync(bookQuery, 1);
                    if (results.Count > 0) books.Add(results[0]);
                }
            }
            ViewBag.Books = books;
            return View();
        }
    }
}
