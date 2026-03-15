using BookEase.Data;
using BookEase.Models;
using Microsoft.EntityFrameworkCore;

namespace BookEase.Services
{
    public interface IBookService
    {
        Task<List<Book>> GetActiveBooksAsync();
    }

    public class BookService : IBookService
    {
        private readonly ApplicationDbContext _context;

        public BookService(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<List<Book>> GetActiveBooksAsync()
        {
            // Explicit projection keeps Author and ImageUrl in all book reads.
            return await _context.Books
                .Where(b => b.IsActive)
                .Select(b => new Book
                {
                    Id = b.Id,
                    Title = b.Title,
                    Author = b.Author,
                    ISBN = b.ISBN,
                    Description = b.Description,
                    Price = b.Price,
                    Stock = b.Stock,
                    ImageUrl = b.ImageUrl,
                    Category = b.Category,
                    PublishedDate = b.PublishedDate,
                    IsActive = b.IsActive
                })
                .OrderByDescending(b => b.Id)
                .ToListAsync();
        }
    }
}
