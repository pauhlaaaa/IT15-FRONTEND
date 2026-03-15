using System.Text.Json;
using BookEase.Data;
using BookEase.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookEase.ViewComponents
{
    public class CartSummaryViewComponent : ViewComponent
    {
        private readonly ApplicationDbContext _context;

        public CartSummaryViewComponent(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<IViewComponentResult> InvokeAsync()
        {
            var count = await GetCartCountAsync();
            return View(count);
        }

        private async Task<int> GetCartCountAsync()
        {
            var userIdStr = HttpContext.User.FindFirst("UserId")?.Value;
            if (int.TryParse(userIdStr, out var userId))
            {
                return await _context.CartItems
                    .Where(c => c.UserId == userId)
                    .SumAsync(c => c.Quantity);
            }

            var guestJson = HttpContext.Session.GetString("GuestCart");
            if (!string.IsNullOrEmpty(guestJson))
            {
                try
                {
                    var items = JsonSerializer.Deserialize<List<GuestCartItem>>(guestJson);
                    return items?.Sum(i => i.Quantity) ?? 0;
                }
                catch
                {
                    return 0;
                }
            }

            return 0;
        }
    }
}
