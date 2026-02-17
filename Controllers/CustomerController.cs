using BookEase.Data;
using BookEase.Models;
using BookEase.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookEase.Controllers
{
    public class CustomerController : Controller
    {
        private readonly IGoogleBooksService _googleBooksService;
        private readonly ApplicationDbContext _context;

        public CustomerController(IGoogleBooksService googleBooksService, ApplicationDbContext context)
        {
            _googleBooksService = googleBooksService;
            _context = context;
        }

        private int? GetLoggedInUserId()
        {
            var userIdStr = User.FindFirst("UserId")?.Value;
            if (int.TryParse(userIdStr, out var userId)) return userId;
            return null;
        }

        private List<CartItem> GetCart()
        {
            var userId = GetLoggedInUserId();
            if (userId.HasValue)
                return _context.CartItems.Where(c => c.UserId == userId.Value).OrderBy(c => c.AddedAt).ToList();
            return new List<CartItem>();
        }

        // ── Account Overview ──
        [HttpGet]
        public async Task<IActionResult> Account()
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
                    .Where(o => o.UserId == userId.Value)
                    .OrderByDescending(o => o.OrderDate)
                    .Take(5)
                    .Include(o => o.Items)
                    .ToListAsync();
                ViewBag.RecentOrders = recentOrders;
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

            ViewBag.Orders = orders;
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
                    .FirstOrDefaultAsync(o => o.Id == orderId && o.UserId == userId.Value);
            }
            else if (!string.IsNullOrEmpty(id) && userId.HasValue)
            {
                order = await _context.Orders
                    .Include(o => o.Items)
                    .Include(o => o.Payments)
                    .FirstOrDefaultAsync(o => o.OrderNumber == id && o.UserId == userId.Value);
            }

            ViewBag.Order = order;
            return View();
        }

        // ── Invoices (from DB) ──
        [HttpGet]
        public async Task<IActionResult> Invoices()
        {
            ViewData["Title"] = "My Invoices";
            ViewData["ActiveMenu"] = "invoices";

            var userId = GetLoggedInUserId();
            var invoices = userId.HasValue
                ? await _context.Invoices
                    .Include(i => i.Order)
                    .Where(i => i.Order != null && i.Order.UserId == userId.Value)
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
                    .Where(t => t.UserId == userId.Value)
                    .OrderByDescending(t => t.CreatedDate).ToListAsync()
                : new List<SupportTicket>();

            ViewBag.Tickets = tickets;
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
                    .Include(t => t.Replies.OrderBy(r => r.CreatedDate))
                    .FirstOrDefaultAsync(t => t.Id == ticketId && t.UserId == userId.Value);
            }

            ViewBag.Ticket = ticket;
            return View();
        }

        [HttpGet]
        public IActionResult SubmitTicket()
        {
            ViewData["Title"] = "Submit Ticket";
            ViewData["ActiveMenu"] = "support";
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> CreateTicket(string subject, string description, int? orderId)
        {
            var userId = GetLoggedInUserId();
            if (!userId.HasValue) return RedirectToAction("Login", "Account");

            var ticket = new SupportTicket
            {
                UserId = userId.Value,
                OrderId = orderId,
                TicketNumber = $"TKT-{DateTime.UtcNow:yyyyMMdd}-{new Random().Next(1000, 9999)}",
                Subject = subject ?? "",
                Description = description ?? "",
                Status = "Open",
                CreatedDate = DateTime.UtcNow
            };
            _context.SupportRequests.Add(ticket);
            await _context.SaveChangesAsync();

            TempData["TicketMsg"] = "Ticket submitted successfully!";
            return RedirectToAction("Support");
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
                var orders = await _context.Orders.Where(o => o.UserId == userId.Value).Include(o => o.Items).ToListAsync();
                ViewBag.TotalOrders = orders.Count;
                ViewBag.TotalSpent = orders.Sum(o => o.TotalAmount);
                ViewBag.TotalBooks = orders.SelectMany(o => o.Items).Sum(i => i.Quantity);
            }
            return View();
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

        // ── Addresses (keep session for now as no Address table in ERD) ──
        private List<Dictionary<string, string>> GetAddresses()
        {
            var json = HttpContext.Session.GetString("Addresses");
            if (string.IsNullOrEmpty(json))
            {
                var defaults = new List<Dictionary<string, string>> {
                    new() { ["id"] = "1", ["label"] = "Home", ["address"] = "123 Main Street, Quezon City, Metro Manila 1105", ["phone"] = "+63 912 345 6789", ["isDefault"] = "true" },
                };
                HttpContext.Session.SetString("Addresses", System.Text.Json.JsonSerializer.Serialize(defaults));
                return defaults;
            }
            return System.Text.Json.JsonSerializer.Deserialize<List<Dictionary<string, string>>>(json) ?? new();
        }

        private void SaveAddresses(List<Dictionary<string, string>> addresses)
        {
            HttpContext.Session.SetString("Addresses", System.Text.Json.JsonSerializer.Serialize(addresses));
        }

        [HttpGet]
        public IActionResult Addresses()
        {
            ViewData["Title"] = "Saved Addresses"; ViewData["ActiveMenu"] = "addresses";
            ViewBag.Addresses = GetAddresses(); ViewBag.AddressMsg = TempData["AddressMsg"];
            return View();
        }

        [HttpPost]
        public IActionResult SaveAddress(string id, string label, string address, string phone, string isDefault)
        {
            var addresses = GetAddresses();
            if (string.IsNullOrEmpty(id) || id == "0")
            {
                var newId = (addresses.Count > 0 ? addresses.Max(a => int.Parse(a["id"])) + 1 : 1).ToString();
                if (isDefault == "true") addresses.ForEach(a => a["isDefault"] = "false");
                addresses.Add(new Dictionary<string, string> { ["id"] = newId, ["label"] = label ?? "Home", ["address"] = address ?? "", ["phone"] = phone ?? "", ["isDefault"] = isDefault ?? "false" });
                TempData["AddressMsg"] = "Address added successfully!";
            }
            else
            {
                var addr = addresses.FirstOrDefault(a => a["id"] == id);
                if (addr != null)
                {
                    if (isDefault == "true") addresses.ForEach(a => a["isDefault"] = "false");
                    addr["label"] = label ?? addr["label"]; addr["address"] = address ?? addr["address"];
                    addr["phone"] = phone ?? addr["phone"]; addr["isDefault"] = isDefault ?? addr["isDefault"];
                    TempData["AddressMsg"] = "Address updated successfully!";
                }
            }
            SaveAddresses(addresses);
            return RedirectToAction("Addresses");
        }

        [HttpPost]
        public IActionResult DeleteAddress(string id)
        {
            var addresses = GetAddresses();
            addresses.RemoveAll(a => a["id"] == id);
            SaveAddresses(addresses);
            TempData["AddressMsg"] = "Address deleted.";
            return RedirectToAction("Addresses");
        }

        // ── Google Books ──
        [HttpGet]
        public async Task<IActionResult> BookDetails(string id)
        {
            ViewData["Title"] = "Book Details";
            ViewBag.BookId = id ?? "BK-001";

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
            var isLoggedIn = User.Identity?.IsAuthenticated == true
                          || HttpContext.Session.GetString("IsLoggedIn") == "true";
            if (!isLoggedIn) return RedirectToAction("Login", "Account", new { returnUrl = "/Customer/Checkout" });

            // Ensure session has user info (may be lost if session expired but cookie is still valid)
            var userId = GetLoggedInUserId();
            if (userId.HasValue)
            {
                var user = await _context.Users.FindAsync(userId.Value);
                if (user != null)
                {
                    if (string.IsNullOrEmpty(HttpContext.Session.GetString("UserEmail")))
                        HttpContext.Session.SetString("UserEmail", user.Email);
                    if (string.IsNullOrEmpty(HttpContext.Session.GetString("UserFullName")))
                        HttpContext.Session.SetString("UserFullName", user.FullName);
                    if (string.IsNullOrEmpty(HttpContext.Session.GetString("IsLoggedIn")))
                        HttpContext.Session.SetString("IsLoggedIn", "true");
                }
            }

            var cart = GetCart();
            if (!cart.Any()) { TempData["Error"] = "Your cart is empty."; return RedirectToAction("Index", "Cart"); }

            ViewData["Title"] = "Checkout"; ViewData["IsLoggedIn"] = true; ViewBag.CartItems = cart;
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
