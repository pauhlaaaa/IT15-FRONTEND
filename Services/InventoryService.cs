using BookEase.Data;
using BookEase.Models;
using Microsoft.EntityFrameworkCore;

namespace BookEase.Services
{
    public interface IInventoryService
    {
        Task<List<InventoryStatusView>> GetInventoryStatusAsync();
    }

    public class InventoryService : IInventoryService
    {
        private readonly ApplicationDbContext _context;

        public InventoryService(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<List<InventoryStatusView>> GetInventoryStatusAsync()
        {
            // Author and ImageUrl are included to avoid missing-column issues
            // when this service is used for inventory projections.
            return await _context.InventoryStatusView
                .Select(v => new InventoryStatusView
                {
                    BookId = v.BookId,
                    Title = v.Title,
                    Author = v.Author,
                    ISBN = v.ISBN,
                    Category = v.Category,
                    Price = v.Price,
                    StocksLeft = v.StocksLeft,
                    ImageUrl = v.ImageUrl,
                    TotalSold = v.TotalSold,
                    Status = v.Status
                })
                .OrderBy(v => v.Title)
                .ToListAsync();
        }
    }
}
