using BookEase.Data;
using BookEase.Models;
using BookEase.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookEase.Controllers
{
    public class DeliveryInfoRequest
    {
        public string? Name { get; set; }
        public string? Email { get; set; }
        public string? Address { get; set; }
        public string? City { get; set; }
        public string? PostalCode { get; set; }
        public string? Phone { get; set; }
    }

    public class CartController : Controller
    {
        private readonly IPayMongoService _payMongoService;
        private readonly ApplicationDbContext _context;

        public CartController(IPayMongoService payMongoService, ApplicationDbContext context)
        {
            _payMongoService = payMongoService;
            _context = context;
        }

        private int? GetLoggedInUserId()
        {
            var userIdStr = User.FindFirst("UserId")?.Value;
            if (int.TryParse(userIdStr, out var userId))
                return userId;
            return null;
        }

        private List<CartItem> GetCart()
        {
            var userId = GetLoggedInUserId();
            if (userId.HasValue)
            {
                return _context.CartItems
                    .Where(c => c.UserId == userId.Value)
                    .OrderBy(c => c.AddedAt)
                    .ToList();
            }
            return new List<CartItem>();
        }

        [HttpGet]
        public IActionResult Index()
        {
            var cart = GetCart();
            ViewBag.CartItems = cart;
            ViewBag.CartCount = cart.Sum(i => i.Quantity);
            return View();
        }

        [AcceptVerbs("GET", "POST")]
        public async Task<IActionResult> AddToCart(string bookTitle, decimal price, string imageUrl)
        {
            var userId = GetLoggedInUserId();
            if (!userId.HasValue)
            {
                TempData["Error"] = "Please log in to add items to your cart.";
                return RedirectToAction("Login", "Account", new { returnUrl = Request.Headers["Referer"].ToString() });
            }

            var existingItem = await _context.CartItems
                .FirstOrDefaultAsync(c => c.UserId == userId.Value && c.Title == bookTitle);

            if (existingItem != null)
            {
                existingItem.Quantity++;
            }
            else
            {
                _context.CartItems.Add(new CartItem
                {
                    UserId = userId.Value,
                    Title = bookTitle ?? "",
                    Price = price,
                    ImageUrl = imageUrl ?? "",
                    Quantity = 1,
                    AddedAt = DateTime.UtcNow
                });
            }

            await _context.SaveChangesAsync();
            return RedirectToAction("Index");
        }

        [HttpPost]
        public IActionResult SaveDeliveryInfo([FromBody] DeliveryInfoRequest info)
        {
            if (info != null)
            {
                HttpContext.Session.SetString("DeliveryName", info.Name ?? "");
                HttpContext.Session.SetString("DeliveryEmail", info.Email ?? "");
                HttpContext.Session.SetString("DeliveryAddress", info.Address ?? "");
                HttpContext.Session.SetString("DeliveryCity", info.City ?? "");
                HttpContext.Session.SetString("DeliveryPostalCode", info.PostalCode ?? "");
                HttpContext.Session.SetString("DeliveryPhone", info.Phone ?? "");
            }
            return Ok();
        }

        [HttpGet]
        public async Task<IActionResult> Checkout()
        {
            var userId = GetLoggedInUserId();
            if (!userId.HasValue)
                return RedirectToAction("Login", "Account", new { returnUrl = "/Cart/Checkout" });

            var cart = await _context.CartItems.Where(c => c.UserId == userId.Value).ToListAsync();
            if (!cart.Any())
            {
                TempData["Error"] = "Your cart is empty. Please add items before checking out.";
                return RedirectToAction("Index");
            }

            // PayMongo requires all line items to have amount > 0 (minimum 100 centavos / ₱1.00)
            // Filter out free items and ensure minimum price
            var payableItems = cart.Where(i => i.Price > 0).ToList();
            if (!payableItems.Any())
            {
                TempData["Error"] = "All items in your cart are free. Unable to create a payment session.";
                return RedirectToAction("Checkout", "Customer");
            }

            var baseUrl = $"{Request.Scheme}://{Request.Host}";
            var successUrl = $"{baseUrl}/Cart/CheckoutSuccess";
            var cancelUrl = $"{baseUrl}/Cart/CheckoutCancel";

            var user = await _context.Users.FindAsync(userId.Value);
            var userEmail = user?.Email ?? "customer";
            var description = $"BookEase order for {userEmail} - {cart.Sum(i => i.Quantity)} item(s)";

            var checkoutUrl = await _payMongoService.CreateCheckoutSessionAsync(payableItems, successUrl, cancelUrl, description);

            if (string.IsNullOrEmpty(checkoutUrl))
            {
                TempData["Error"] = "Unable to create payment session. Please try again later.";
                return RedirectToAction("Checkout", "Customer");
            }

            return Redirect(checkoutUrl);
        }

        [HttpGet]
        public async Task<IActionResult> CheckoutSuccess()
        {
            var userId = GetLoggedInUserId();
            if (!userId.HasValue)
                return RedirectToAction("Login", "Account");

            var cartItems = await _context.CartItems.Where(c => c.UserId == userId.Value).ToListAsync();
            if (!cartItems.Any())
                return View();

            var subtotal = cartItems.Sum(i => i.Price * i.Quantity);
            var shipping = 50.00m;
            var tax = subtotal * 0.12m;
            var total = subtotal + shipping + tax;

            var order = new Order
            {
                UserId = userId.Value,
                OrderNumber = $"ORD-{DateTime.UtcNow:yyyyMMdd}-{new Random().Next(1000, 9999)}",
                OrderDate = DateTime.UtcNow,
                TotalAmount = total,
                PaymentStatus = "Paid",
                ShippingStatus = "Processing"
            };
            _context.Orders.Add(order);
            await _context.SaveChangesAsync();

            foreach (var ci in cartItems)
            {
                _context.OrderItems.Add(new OrderItem
                {
                    OrderId = order.Id,
                    BookId = ci.BookId,
                    BookTitle = ci.Title,
                    ImageUrl = ci.ImageUrl,
                    Quantity = ci.Quantity,
                    Subtotal = ci.Price * ci.Quantity
                });
            }

            _context.Payments.Add(new Payment
            {
                OrderId = order.Id,
                PaymentDate = DateTime.UtcNow,
                Amount = total,
                PaymentStatus = "Paid",
                PaymentMethod = "PayMongo"
            });

            _context.Invoices.Add(new Invoice
            {
                OrderId = order.Id,
                InvoiceNumber = $"INV-{DateTime.UtcNow:yyyyMMdd}-{order.Id:D4}",
                InvoiceDate = DateTime.UtcNow,
                Amount = total
            });

            _context.CartItems.RemoveRange(cartItems);
            await _context.SaveChangesAsync();

            TempData["OrderNumber"] = order.OrderNumber;
            TempData["OrderTotal"] = total.ToString("N2");
            return View();
        }

        [HttpGet]
        public IActionResult CheckoutCancel()
        {
            TempData["Error"] = "Payment was cancelled. Your cart items are still saved.";
            return RedirectToAction("Index");
        }

        [HttpGet]
        public IActionResult OrderConfirmation() => View();

        [HttpPost]
        public async Task<IActionResult> RemoveFromCart(int itemId)
        {
            var userId = GetLoggedInUserId();
            if (!userId.HasValue) return RedirectToAction("Index");
            var item = await _context.CartItems.FirstOrDefaultAsync(c => c.Id == itemId && c.UserId == userId.Value);
            if (item != null)
            {
                _context.CartItems.Remove(item);
                await _context.SaveChangesAsync();
            }
            return RedirectToAction("Index");
        }

        [HttpPost]
        public async Task<IActionResult> UpdateQuantity(int itemId, int quantity)
        {
            var userId = GetLoggedInUserId();
            if (!userId.HasValue) return RedirectToAction("Index");
            var item = await _context.CartItems.FirstOrDefaultAsync(c => c.Id == itemId && c.UserId == userId.Value);
            if (item != null)
            {
                item.Quantity = Math.Max(1, Math.Min(99, quantity));
                await _context.SaveChangesAsync();
            }
            return RedirectToAction("Index");
        }
    }
}
