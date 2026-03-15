using BookEase.Data;
using BookEase.Models;
using BookEase.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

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

public class SessionAddressRequest
{
    public string? RecipientName { get; set; }
    public string? AddressLine1 { get; set; }
    public string? AddressLine2 { get; set; }
    public string? City { get; set; }
    public string? PostalCode { get; set; }
    public string? PhoneNumber { get; set; }
}

public class SelectSavedAddressRequest
{
    public string? AddressId { get; set; }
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

            return GetGuestCartAsCartItems();
        }

        private List<GuestCartItem> GetGuestCart()
        {
            var guestCartJson = HttpContext.Session.GetString("GuestCart");
            if (string.IsNullOrWhiteSpace(guestCartJson))
                return new List<GuestCartItem>();

            try
            {
                return JsonSerializer.Deserialize<List<GuestCartItem>>(guestCartJson) ?? new List<GuestCartItem>();
            }
            catch
            {
                return new List<GuestCartItem>();
            }
        }

        private void SaveGuestCart(List<GuestCartItem> guestCart)
        {
            HttpContext.Session.SetString("GuestCart", JsonSerializer.Serialize(guestCart));
        }

        private static string BuildFullAddress(string? addressLine1, string? addressLine2, string? city, string? postalCode)
        {
            return string.Join(", ", new[]
            {
                addressLine1 ?? string.Empty,
                addressLine2 ?? string.Empty,
                string.Join(" ", new[] { city ?? string.Empty, postalCode ?? string.Empty }.Where(v => !string.IsNullOrWhiteSpace(v)))
            }.Where(v => !string.IsNullOrWhiteSpace(v)));
        }

        private List<CartItem> GetGuestCartAsCartItems()
        {
            var guestCart = GetGuestCart();
            return guestCart
                .Select((item, index) => new CartItem
                {
                    // Use negative IDs so existing update/remove form posts still work for guests.
                    Id = -(index + 1),
                    BookId = item.BookId,
                    Title = item.Title,
                    Price = item.Price,
                    ImageUrl = item.ImageUrl,
                    Quantity = item.Quantity,
                    AddedAt = DateTime.UtcNow
                })
                .ToList();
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
        public async Task<IActionResult> AddToCart(int? bookId, string bookTitle, decimal price, string imageUrl)
        {
            var userId = GetLoggedInUserId();
            if (!userId.HasValue)
            {
                var guestCart = GetGuestCart();
                var existingGuestItem = guestCart.FirstOrDefault(c =>
                    (bookId.HasValue && c.BookId.HasValue && c.BookId.Value == bookId.Value) ||
                    (!bookId.HasValue && string.Equals(c.Title, bookTitle ?? string.Empty, StringComparison.OrdinalIgnoreCase)));

                if (existingGuestItem != null)
                {
                    existingGuestItem.Quantity = Math.Min(99, existingGuestItem.Quantity + 1);
                }
                else
                {
                    guestCart.Add(new GuestCartItem
                    {
                        BookId = bookId,
                        Title = bookTitle ?? string.Empty,
                        Price = price,
                        ImageUrl = imageUrl ?? string.Empty,
                        Quantity = 1
                    });
                }

                SaveGuestCart(guestCart);
                return RedirectToAction("Index");
            }

            var existingItem = await _context.CartItems
                .FirstOrDefaultAsync(c => c.UserId == userId.Value &&
                    ((bookId.HasValue && c.BookId.HasValue && c.BookId.Value == bookId.Value) ||
                     (!bookId.HasValue && c.Title == bookTitle)));

            if (existingItem != null)
            {
                existingItem.Quantity = Math.Min(99, existingItem.Quantity + 1);
            }
            else
            {
                _context.CartItems.Add(new CartItem
                {
                    UserId = userId.Value,
                    BookId = bookId,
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
        public async Task<IActionResult> GetSavedAddresses()
        {
            var userId = GetLoggedInUserId();
            if (!userId.HasValue)
                return Unauthorized(new { success = false, message = "Please log in first." });

            var user = await _context.Users
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == userId.Value);
            var userEmail = user?.Email ?? (User.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value ?? string.Empty);

            var mapped = await _context.CustomerAddresses
                .AsNoTracking()
                .Where(a => a.UserId == userId.Value && a.IsActive)
                .OrderByDescending(a => a.IsDefault)
                .ThenByDescending(a => a.UpdatedAt)
                .Select(a => new
                {
                    id = a.Id.ToString(),
                    label = a.Label,
                    recipientName = a.RecipientName,
                    email = userEmail,
                    addressLine1 = a.AddressLine1,
                    addressLine2 = a.AddressLine2,
                    city = a.City,
                    postalCode = a.PostalCode,
                    phoneNumber = a.PhoneNumber,
                    fullAddress = BuildFullAddress(a.AddressLine1, a.AddressLine2, a.City, a.PostalCode),
                    isDefault = a.IsDefault
                })
                .ToListAsync();

            return Json(new { success = true, addresses = mapped });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateSessionAddress([FromBody] SessionAddressRequest request)
        {
            var userId = GetLoggedInUserId();
            if (!userId.HasValue)
                return Unauthorized(new { success = false, message = "Please log in to update shipping address." });

            var recipientName = (request?.RecipientName ?? string.Empty).Trim();
            var addressLine1 = (request?.AddressLine1 ?? string.Empty).Trim();
            var addressLine2 = (request?.AddressLine2 ?? string.Empty).Trim();
            var city = (request?.City ?? string.Empty).Trim();
            var postalCode = (request?.PostalCode ?? string.Empty).Trim();
            var phoneNumber = (request?.PhoneNumber ?? string.Empty).Trim();

            if (string.IsNullOrWhiteSpace(recipientName) ||
                string.IsNullOrWhiteSpace(addressLine1) ||
                string.IsNullOrWhiteSpace(city) ||
                string.IsNullOrWhiteSpace(postalCode) ||
                string.IsNullOrWhiteSpace(phoneNumber))
            {
                return BadRequest(new { success = false, message = "Please complete all required address fields." });
            }

            if (!phoneNumber.All(char.IsDigit) || phoneNumber.Length != 11)
            {
                return BadRequest(new { success = false, message = "Phone number must be exactly 11 digits." });
            }

            var user = await _context.Users.FindAsync(userId.Value);
            var userEmail = user?.Email ?? (User.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value ?? string.Empty);

            var fullAddress = BuildFullAddress(addressLine1, addressLine2, city, postalCode);

            HttpContext.Session.SetString("DeliveryName", recipientName);
            HttpContext.Session.SetString("DeliveryEmail", userEmail);
            HttpContext.Session.SetString("DeliveryAddress", fullAddress);
            HttpContext.Session.SetString("DeliveryAddressLine1", addressLine1);
            HttpContext.Session.SetString("DeliveryAddressLine2", addressLine2);
            HttpContext.Session.SetString("DeliveryCity", city);
            HttpContext.Session.SetString("DeliveryPostalCode", postalCode);
            HttpContext.Session.SetString("DeliveryPhone", phoneNumber);

            var existingAddresses = await _context.CustomerAddresses
                .Where(a => a.UserId == userId.Value && a.IsActive)
                .ToListAsync();
            foreach (var address in existingAddresses)
            {
                address.IsDefault = false;
                address.UpdatedAt = DateTime.UtcNow;
            }

            var newAddress = new CustomerAddress
            {
                UserId = userId.Value,
                Label = $"Address {(existingAddresses.Count + 1)}",
                RecipientName = recipientName,
                AddressLine1 = addressLine1,
                AddressLine2 = addressLine2,
                City = city,
                PostalCode = postalCode,
                PhoneNumber = phoneNumber,
                IsDefault = true,
                IsActive = true,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };
            _context.CustomerAddresses.Add(newAddress);
            await _context.SaveChangesAsync();

            return Json(new
            {
                success = true,
                savedAddressId = newAddress.Id.ToString(),
                recipientName,
                email = userEmail,
                addressLine1,
                addressLine2,
                city,
                postalCode,
                phoneNumber,
                fullAddress
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SelectSavedAddress([FromBody] SelectSavedAddressRequest request)
        {
            var userId = GetLoggedInUserId();
            if (!userId.HasValue)
                return Unauthorized(new { success = false, message = "Please log in to select a saved address." });

            var addressId = (request?.AddressId ?? string.Empty).Trim();
            if (!int.TryParse(addressId, out var selectedAddressId) || selectedAddressId <= 0)
                return BadRequest(new { success = false, message = "Please select an address." });

            var selected = await _context.CustomerAddresses
                .FirstOrDefaultAsync(a => a.Id == selectedAddressId && a.UserId == userId.Value && a.IsActive);
            if (selected == null)
                return NotFound(new { success = false, message = "Selected address was not found." });

            var allAddresses = await _context.CustomerAddresses
                .Where(a => a.UserId == userId.Value && a.IsActive)
                .ToListAsync();
            foreach (var address in allAddresses)
            {
                address.IsDefault = address.Id == selectedAddressId;
                address.UpdatedAt = DateTime.UtcNow;
            }
            await _context.SaveChangesAsync();

            var recipientName = selected.RecipientName;
            var user = await _context.Users.FindAsync(userId.Value);
            var fallbackEmail = user?.Email ?? (User.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value ?? string.Empty);
            var email = fallbackEmail;

            var addressLine1 = selected.AddressLine1;
            var addressLine2 = selected.AddressLine2;
            var city = selected.City;
            var postalCode = selected.PostalCode;
            var fullAddress = BuildFullAddress(addressLine1, addressLine2, city, postalCode);
            var phoneNumber = selected.PhoneNumber;

            HttpContext.Session.SetString("DeliveryName", recipientName);
            HttpContext.Session.SetString("DeliveryEmail", email);
            HttpContext.Session.SetString("DeliveryAddress", fullAddress);
            HttpContext.Session.SetString("DeliveryAddressLine1", addressLine1);
            HttpContext.Session.SetString("DeliveryAddressLine2", addressLine2);
            HttpContext.Session.SetString("DeliveryCity", city);
            HttpContext.Session.SetString("DeliveryPostalCode", postalCode);
            HttpContext.Session.SetString("DeliveryPhone", phoneNumber);

            return Json(new
            {
                success = true,
                savedAddressId = addressId,
                recipientName,
                email,
                addressLine1,
                addressLine2,
                city,
                postalCode,
                phoneNumber,
                fullAddress
            });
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

            // PayMongo requires all line items to have amount > 0 (minimum 100 centavos / P1.00)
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
            if (!userId.HasValue)
            {
                if (itemId < 0)
                {
                    var guestCart = GetGuestCart();
                    var guestIndex = Math.Abs(itemId) - 1;
                    if (guestIndex >= 0 && guestIndex < guestCart.Count)
                    {
                        guestCart.RemoveAt(guestIndex);
                        SaveGuestCart(guestCart);
                    }
                }

                return RedirectToAction("Index");
            }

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
            if (!userId.HasValue)
            {
                if (itemId < 0)
                {
                    var guestCart = GetGuestCart();
                    var guestIndex = Math.Abs(itemId) - 1;
                    if (guestIndex >= 0 && guestIndex < guestCart.Count)
                    {
                        guestCart[guestIndex].Quantity = Math.Max(1, Math.Min(99, quantity));
                        SaveGuestCart(guestCart);
                    }
                }

                return RedirectToAction("Index");
            }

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
