using System.Text.Json;
using BookEase.Models;
using BookEase.Services;
using Microsoft.AspNetCore.Mvc;

namespace BookEase.Controllers
{
    public class CartController : Controller
    {
        private const string CartSessionKey = "Cart";
        private readonly PayMongoService _payMongoService;

        public CartController(PayMongoService payMongoService)
        {
            _payMongoService = payMongoService;
        }

        private List<CartItem> GetCart()
        {
            var json = HttpContext.Session.GetString(CartSessionKey);
            if (string.IsNullOrEmpty(json))
                return new List<CartItem>();
            try
            {
                return JsonSerializer.Deserialize<List<CartItem>>(json) ?? new List<CartItem>();
            }
            catch
            {
                return new List<CartItem>();
            }
        }

        private void SaveCart(List<CartItem> cart)
        {
            HttpContext.Session.SetString(CartSessionKey, JsonSerializer.Serialize(cart));
        }

        [HttpGet]
        public IActionResult Index()
        {
            ViewBag.CartItems = GetCart();
            ViewBag.CartCount = GetCart().Sum(i => i.Quantity);
            return View();
        }

        private IActionResult AddToCartCore(string bookTitle, decimal price, string imageUrl)
        {
            var cart = GetCart();
            var existingItem = cart.FirstOrDefault(item => item.Title == bookTitle);
            if (existingItem != null)
            {
                existingItem.Quantity++;
            }
            else
            {
                cart.Add(new CartItem
                {
                    Title = bookTitle ?? "",
                    Price = price,
                    ImageUrl = imageUrl ?? "",
                    Quantity = 1,
                    Id = cart.Count > 0 ? cart.Max(i => i.Id) + 1 : 1
                });
            }
            SaveCart(cart);

            return RedirectToAction("Index");
        }

        [AcceptVerbs("GET", "POST")]
        public IActionResult AddToCart(string bookTitle, decimal price, string imageUrl)
        {
            return AddToCartCore(bookTitle, price, imageUrl);
        }

        /// <summary>
        /// Creates a PayMongo checkout session and redirects the user to the hosted payment page.
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> Checkout()
        {
            if (!IsUserLoggedIn())
            {
                return RedirectToAction("Login", "Account", new { returnUrl = "/Cart/Checkout" });
            }

            var cart = GetCart();
            if (!cart.Any())
            {
                TempData["Error"] = "Your cart is empty. Please add items before checking out.";
                return RedirectToAction("Index");
            }

            // Build absolute URLs for PayMongo redirect callbacks
            var baseUrl = $"{Request.Scheme}://{Request.Host}";
            var successUrl = $"{baseUrl}/Cart/CheckoutSuccess";
            var cancelUrl = $"{baseUrl}/Cart/CheckoutCancel";

            var userEmail = HttpContext.Session.GetString("UserEmail") ?? "customer";
            var description = $"BookEase order for {userEmail} - {cart.Sum(i => i.Quantity)} item(s)";

            var checkoutUrl = await _payMongoService.CreateCheckoutSessionAsync(
                cart, successUrl, cancelUrl, description);

            if (string.IsNullOrEmpty(checkoutUrl))
            {
                TempData["Error"] = "Unable to create payment session. Please try again later.";
                return RedirectToAction("Index");
            }

            // Redirect user to PayMongo's hosted checkout page
            return Redirect(checkoutUrl);
        }

        /// <summary>
        /// Called when PayMongo redirects back after successful payment.
        /// </summary>
        [HttpGet]
        public IActionResult CheckoutSuccess()
        {
            if (!IsUserLoggedIn())
            {
                return RedirectToAction("Login", "Account");
            }

            // Clear the cart after successful payment
            var cart = GetCart();
            cart.Clear();
            SaveCart(cart);

            return View();
        }

        /// <summary>
        /// Called when the user cancels payment on PayMongo's checkout page.
        /// </summary>
        [HttpGet]
        public IActionResult CheckoutCancel()
        {
            TempData["Error"] = "Payment was cancelled. Your cart items are still saved.";
            return RedirectToAction("Index");
        }

        [HttpGet]
        public IActionResult OrderConfirmation()
        {
            return View();
        }

        [HttpPost]
        public IActionResult RemoveFromCart(int itemId)
        {
            var cart = GetCart();
            cart.RemoveAll(i => i.Id == itemId);
            SaveCart(cart);
            return RedirectToAction("Index");
        }

        [HttpPost]
        public IActionResult UpdateQuantity(int itemId, int quantity)
        {
            var cart = GetCart();
            var item = cart.FirstOrDefault(i => i.Id == itemId);
            if (item != null)
            {
                item.Quantity = Math.Max(1, Math.Min(99, quantity));
                SaveCart(cart);
            }
            return RedirectToAction("Index");
        }

        private bool IsUserLoggedIn()
        {
            return HttpContext.Session.GetString("IsLoggedIn") == "true";
        }
    }
}
