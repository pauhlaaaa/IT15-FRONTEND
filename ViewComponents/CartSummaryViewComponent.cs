using System.Text.Json;
using BookEase.Models;
using Microsoft.AspNetCore.Mvc;

namespace BookEase.ViewComponents
{
    public class CartSummaryViewComponent : ViewComponent
    {
        public IViewComponentResult Invoke()
        {
            var count = GetCartCount();
            return View(count);
        }

        private int GetCartCount()
        {
            var json = HttpContext.Session.GetString("Cart");
            if (string.IsNullOrEmpty(json)) return 0;
            try
            {
                var cart = JsonSerializer.Deserialize<List<CartItem>>(json);
                return cart?.Sum(i => i.Quantity) ?? 0;
            }
            catch { return 0; }
        }
    }
}
