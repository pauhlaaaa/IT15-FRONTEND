using System.Diagnostics;
using System.Security.Claims;
using BookEase.Data;
using BookEase.Models;
using BookEase.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookEase.Controllers
{
    public class HomeController : Controller
    {
        private readonly ILogger<HomeController> _logger;
        private readonly IGoogleBooksService _googleBooksService;
        private readonly ApplicationDbContext _context;

        public HomeController(ILogger<HomeController> logger, IGoogleBooksService googleBooksService, ApplicationDbContext context)
        {
            _logger = logger;
            _googleBooksService = googleBooksService;
            _context = context;
        }

        public async Task<IActionResult> Index()
        {
            var featuredQueries = new[]
            {
                "Noli Me Tangere Jose Rizal",
                "El Filibusterismo Jose Rizal",
                "The Little Prince Antoine de Saint-Exupery",
                "Florante at Laura Francisco Balagtas",
                "Think and Grow Rich Napoleon Hill",
                "Atomic Habits James Clear",
                "Rich Dad Poor Dad Robert Kiyosaki",
                "The Alchemist Paulo Coelho",
            };

            var featured = new List<GoogleBookResult>();
            foreach (var q in featuredQueries)
            {
                var results = await _googleBooksService.SearchBooksAsync(q, 1);
                if (results.Count > 0) featured.Add(results[0]);
            }

            ViewBag.FeaturedBooks = featured;
            return View();
        }

        public IActionResult Search(string q)
        {
            return RedirectToAction("Search", "Customer", new { q });
        }

        [HttpGet]
        public async Task<IActionResult> GetCustomerNotifications()
        {
            var userIdStr = User.FindFirst("UserId")?.Value;
            if (!int.TryParse(userIdStr, out var userId))
                return Json(new { count = 0, notifications = new List<object>() });

            var notifications = new List<object>();

            var pendingOrders = await _context.Orders
                .Where(o => o.UserId == userId && (o.ShippingStatus == "Pending" || o.ShippingStatus == "Processing"))
                .CountAsync();
            if (pendingOrders > 0)
                notifications.Add(new { icon = "order", message = $"You have {pendingOrders} order(s) in progress", type = "info", link = "/Customer/Orders", time = "Now" });

            var shippedOrders = await _context.Orders
                .Where(o => o.UserId == userId && o.ShippingStatus == "Shipped")
                .CountAsync();
            if (shippedOrders > 0)
                notifications.Add(new { icon = "shipped", message = $"{shippedOrders} order(s) have been shipped!", type = "success", link = "/Customer/Orders", time = "Recent" });

            var deliveredOrders = await _context.Orders
                .Where(o => o.UserId == userId && o.ShippingStatus == "Delivered" && o.OrderDate >= DateTime.UtcNow.AddDays(-7))
                .CountAsync();
            if (deliveredOrders > 0)
                notifications.Add(new { icon = "delivered", message = $"{deliveredOrders} order(s) delivered this week", type = "success", link = "/Customer/Orders", time = "This week" });

            var openTickets = await _context.SupportRequests
                .Where(t => t.UserId == userId && (t.Status == "Open" || t.Status == "In Progress"))
                .CountAsync();
            if (openTickets > 0)
                notifications.Add(new { icon = "ticket", message = $"{openTickets} active support ticket(s)", type = "warning", link = "/Customer/Support", time = "Active" });

            var recentPayments = await _context.Payments
                .Where(p => p.Order != null && p.Order.UserId == userId && p.PaymentStatus == "Pending")
                .CountAsync();
            if (recentPayments > 0)
                notifications.Add(new { icon = "payment", message = $"{recentPayments} payment(s) pending", type = "danger", link = "/Customer/PaymentHistory", time = "Pending" });

            return Json(new { count = notifications.Count, notifications });
        }

        public IActionResult Privacy()
        {
            return View();
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}
