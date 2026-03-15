using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using BookEase.Data;
using BookEase.Models;
using BookEase.Services;

namespace BookEase.Controllers.Staff
{
    public class BooksController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly AuditLogService _audit;

        public BooksController(ApplicationDbContext context, AuditLogService audit)
        {
            _context = context;
            _audit = audit;
        }

        // GET: Staff/Books
        public async Task<IActionResult> Index()
        {
            var books = await _context.Books.Where(b => b.IsActive).ToListAsync();
            return View(books);
        }

        // GET: Staff/Books/Details/5
        public async Task<IActionResult> Details(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var book = await _context.Books
                .Where(b => b.IsActive)
                .FirstOrDefaultAsync(m => m.Id == id);
            
            if (book == null)
            {
                return NotFound();
            }

            return View(book);
        }

        // GET: Staff/Books/Create
        public IActionResult Create()
        {
            return View();
        }

        // POST: Staff/Books/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create([Bind("Id,Title,Author,ISBN,Description,Price,Stock,ImageUrl,Category,PublishedDate")] Book book)
        {
            if (ModelState.IsValid)
            {
                _context.Add(book);
                await _context.SaveChangesAsync();

                var inventory = await _context.Inventory.FirstOrDefaultAsync(i => i.BookId == book.Id);
                if (inventory == null)
                {
                    _context.Inventory.Add(new Inventory
                    {
                        BookId = book.Id,
                        Quantity = book.Stock,
                        LowStockThreshold = 5,
                        LastUpdated = DateTime.UtcNow
                    });
                }
                else
                {
                    inventory.Quantity = book.Stock;
                    inventory.LastUpdated = DateTime.UtcNow;
                }
                await _context.SaveChangesAsync();
                return RedirectToAction(nameof(Index));
            }
            return View(book);
        }

        // GET: Staff/Books/Edit/5
        public async Task<IActionResult> Edit(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var book = await _context.Books
                .Where(b => b.IsActive)
                .FirstOrDefaultAsync(b => b.Id == id);
            if (book == null)
            {
                return NotFound();
            }
            return View(book);
        }

        // POST: Staff/Books/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, [Bind("Id,Title,Author,ISBN,Description,Price,Stock,ImageUrl,Category,PublishedDate")] Book book)
        {
            if (id != book.Id)
            {
                return NotFound();
            }

            if (ModelState.IsValid)
            {
                try
                {
                    _context.Update(book);
                    await _context.SaveChangesAsync();

                    var inventory = await _context.Inventory.FirstOrDefaultAsync(i => i.BookId == book.Id);
                    if (inventory == null)
                    {
                        _context.Inventory.Add(new Inventory
                        {
                            BookId = book.Id,
                            Quantity = book.Stock,
                            LowStockThreshold = 5,
                            LastUpdated = DateTime.UtcNow
                        });
                    }
                    else
                    {
                        inventory.Quantity = book.Stock;
                        inventory.LastUpdated = DateTime.UtcNow;
                    }
                    await _context.SaveChangesAsync();

                    var actorEmail = User.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value ?? "unknown";
                    await _audit.LogAsync("Update", "Security", $"Book edited in Book Management by Staff ({actorEmail}): {book.Title} (ID: {book.Id})");
                }
                catch (DbUpdateConcurrencyException)
                {
                    if (!BookExists(book.Id))
                    {
                        return NotFound();
                    }
                    else
                    {
                        throw;
                    }
                }
                return RedirectToAction(nameof(Index));
            }
            return View(book);
        }

        // GET: Staff/Books/Delete/5
        public async Task<IActionResult> Delete(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var book = await _context.Books
                .Where(b => b.IsActive)
                .FirstOrDefaultAsync(m => m.Id == id);
                
            if (book == null)
            {
                return NotFound();
            }

            return View(book);
        }

        // POST: Staff/Books/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            var book = await _context.Books.FindAsync(id);
            if (book != null)
            {
                book.IsActive = false;
                await _context.SaveChangesAsync();
            }
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateStock(int bookId, int stock)
        {
            var book = await _context.Books.FindAsync(bookId);
            if (book != null)
            {
                book.Stock = stock;
                var inventory = await _context.Inventory.FirstOrDefaultAsync(i => i.BookId == book.Id);
                if (inventory == null)
                {
                    _context.Inventory.Add(new Inventory
                    {
                        BookId = book.Id,
                        Quantity = stock,
                        LowStockThreshold = 5,
                        LastUpdated = DateTime.UtcNow
                    });
                }
                else
                {
                    inventory.Quantity = stock;
                    inventory.LastUpdated = DateTime.UtcNow;
                }
                await _context.SaveChangesAsync();
                TempData["BookMsg"] = $"Stock for \"{book.Title}\" updated to {stock}.";
            }
            return RedirectToAction(nameof(Index));
        }

        private bool BookExists(int id)
        {
            return _context.Books.Any(e => e.Id == id && e.IsActive);
        }
    }
}
