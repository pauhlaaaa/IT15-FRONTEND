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

        private static readonly string[] FeaturedQueries = new[]
        {
            "intitle:atomic habits james clear",
            "intitle:the alchemist paulo coelho",
            "intitle:rich dad poor dad kiyosaki",
            "intitle:harry potter sorcerer's stone rowling",
            "intitle:the great gatsby fitzgerald",
            "intitle:to kill a mockingbird harper lee",
            "intitle:1984 george orwell",
            "intitle:sapiens yuval harari",
            "intitle:the little prince saint-exupery",
            "intitle:think and grow rich napoleon hill",
            "intitle:educated tara westover",
            "intitle:the subtle art of not giving mark manson",
            "intitle:dune frank herbert",
            "intitle:the power of habit charles duhigg",
            "intitle:becoming michelle obama",
            "intitle:where the crawdads sing delia owens",
            "intitle:the midnight library matt haig",
            "intitle:project hail mary andy weir",
            "intitle:the seven husbands evelyn hugo",
            "intitle:a man called ove fredrik backman",
            "intitle:the book thief markus zusak",
            "intitle:the hunger games suzanne collins",
            "intitle:the fault in our stars john green",
            "intitle:gone girl gillian flynn",
        };

        private static readonly string[] DiscoveryQueries = new[]
        {
            "subject:fiction bestseller",
            "subject:non-fiction award",
            "subject:business entrepreneurship",
            "subject:self-help habits",
            "subject:science technology",
            "subject:history world",
            "subject:young adult fiction",
            "subject:mystery thriller",
            "subject:romance fiction",
            "subject:fantasy novels",
            "subject:biography memoir",
            "subject:classic literature",
            "subject:children books",
            "subject:academic textbooks",
            "subject:productivity success"
        };

        public async Task<IActionResult> Index()
        {
            try
            {
                await ArchiveBadBooks();
                await BackfillMissingBookMetadataAsync();

                const int desiredCatalogCount = 260;
                const int maxImportPerRequest = 120;

                var activeCount = await _context.Books.CountAsync(b => b.IsActive);
                var importTarget = Math.Min(maxImportPerRequest, Math.Max(0, desiredCatalogCount - activeCount));

                var googleResults = new List<GoogleBookResult>();
                try
                {
                    var queryPool = FeaturedQueries.Concat(DiscoveryQueries);
                    var candidateTarget = Math.Max(importTarget * 10, 60);
                    foreach (var query in queryPool)
                    {
                        if (googleResults.Count >= candidateTarget) break;
                        var results = await _googleBooksService.SearchBooksAsync(query, 8);
                        foreach (var result in results)
                        {
                            var hasAuthor = result.Authors != null && result.Authors.Count > 0;
                            if (!hasAuthor || string.IsNullOrWhiteSpace(result.Title)) continue;
                            var duplicate = googleResults.Any(g =>
                                (!string.IsNullOrWhiteSpace(g.ISBN) && !string.IsNullOrWhiteSpace(result.ISBN) && g.ISBN == result.ISBN) ||
                                (g.Title == result.Title && g.AuthorsDisplay == result.AuthorsDisplay));
                            if (!duplicate) googleResults.Add(result);
                            if (googleResults.Count >= candidateTarget) break;
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to fetch Google Books for homepage");
                }

                if (googleResults.Count < Math.Max(importTarget * 2, 20))
                {
                    var fallback = GetFallbackFeaturedBooks();
                    foreach (var fb in fallback)
                    {
                        var duplicate = googleResults.Any(g =>
                            (!string.IsNullOrWhiteSpace(g.ISBN) && !string.IsNullOrWhiteSpace(fb.ISBN) && g.ISBN == fb.ISBN) ||
                            (g.Title == fb.Title && g.AuthorsDisplay == fb.AuthorsDisplay));
                        if (!duplicate) googleResults.Add(fb);
                        if (googleResults.Count >= Math.Max(importTarget * 2, 20)) break;
                    }
                }

                var importedCount = 0;
                var rng = new Random();
                var existingIsbns = (await _context.Books
                    .Where(b => b.IsActive && !string.IsNullOrEmpty(b.ISBN))
                    .Select(b => b.ISBN)
                    .ToListAsync())
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);

                var existingTitleAuthors = (await _context.Books
                    .Where(b => b.IsActive)
                    .Select(b => new { b.Title, b.Author })
                    .ToListAsync())
                    .Select(x => $"{(x.Title ?? "").Trim().ToLowerInvariant()}|{(x.Author ?? "").Trim().ToLowerInvariant()}")
                    .ToHashSet();

                var booksToAdd = new List<Book>();
                foreach (var g in googleResults)
                {
                    if (importTarget > 0 && booksToAdd.Count >= importTarget) break;

                    var title = Limit((g.Title ?? string.Empty).Trim(), 100);
                    var author = Limit((g.Authors.Count > 0 ? string.Join(", ", g.Authors) : string.Empty).Trim(), 100);
                    var isbn = Limit((g.ISBN ?? string.Empty).Trim(), 20);
                    var description = Limit(g.Description ?? string.Empty, 500);

                    if (string.IsNullOrEmpty(title) || string.IsNullOrEmpty(author)) continue;
                    if (string.IsNullOrEmpty(isbn) || !HasMeaningfulDescription(description))
                    {
                        var resolved = await TryResolveBookMetadataAsync(title, author);
                        if (string.IsNullOrEmpty(isbn))
                            isbn = resolved.Isbn;
                        if (!HasMeaningfulDescription(description))
                            description = resolved.Description;
                    }

                    // Guarantee ISBN presence for Google-imported catalog entries.
                    if (string.IsNullOrEmpty(isbn)) continue;
                    if (!HasMeaningfulDescription(description))
                        description = "No description available.";

                    try
                    {
                        var titleAuthorKey = $"{title.ToLowerInvariant()}|{author.ToLowerInvariant()}";
                        var exists = (!string.IsNullOrEmpty(isbn) && existingIsbns.Contains(isbn))
                                     || existingTitleAuthors.Contains(titleAuthorKey);

                        if (exists) continue;

                        var randomPrice = Math.Round((decimal)(rng.Next(199, 999) + rng.NextDouble()), 2);

                        var book = new Book
                        {
                            Title = title,
                            Author = author,
                            ISBN = isbn,
                            Description = description,
                            Price = randomPrice,
                            Stock = 0,
                            Category = Limit(!string.IsNullOrEmpty(g.Category) ? g.Category : "General", 50),
                            ImageUrl = Limit(g.ThumbnailUrl ?? string.Empty, 200),
                            PublishedDate = DateTime.Now
                        };
                        booksToAdd.Add(book);
                        if (!string.IsNullOrEmpty(isbn)) existingIsbns.Add(isbn);
                        existingTitleAuthors.Add(titleAuthorKey);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Failed to import book: {Title}", title);
                    }
                }

                if (booksToAdd.Count > 0)
                {
                    _context.Books.AddRange(booksToAdd);
                    await _context.SaveChangesAsync();

                    _context.Inventory.AddRange(booksToAdd.Select(b => new Inventory { BookId = b.Id, Quantity = 0 }));
                    await _context.SaveChangesAsync();
                    importedCount = booksToAdd.Count;
                }

                if (importedCount > 0)
                    _logger.LogInformation("Auto-imported {Count} new books from Google Books API", importedCount);

                await EnsurePurchasableCatalogStockAsync();

                var catalogCandidates = await _context.Books
                    .Where(b => b.IsActive)
                    .ToListAsync();

                var candidateIds = catalogCandidates.Select(b => b.Id).ToList();
                var inventoryLastUpdated = await _context.Inventory
                    .Where(i => candidateIds.Contains(i.BookId))
                    .ToDictionaryAsync(i => i.BookId, i => i.LastUpdated);

                DateTime GetLastUpdated(int bookId) =>
                    inventoryLastUpdated.TryGetValue(bookId, out var updatedAt) ? updatedAt : DateTime.MinValue;

                var availableBooks = catalogCandidates
                    .Where(b => b.Stock > 0)
                    .OrderByDescending(b => GetLastUpdated(b.Id))
                    .ThenByDescending(b => b.Stock)
                    .ThenByDescending(b => b.PublishedDate)
                    .ThenByDescending(b => b.Id)
                    .ToList();

                var unavailableBooks = catalogCandidates
                    .Where(b => b.Stock <= 0)
                    .OrderByDescending(b => GetLastUpdated(b.Id))
                    .ThenByDescending(b => b.PublishedDate)
                    .ThenByDescending(b => b.Id)
                    .ToList();

                var maxCatalogCount = 120;
                var catalogBooks = new List<Book>(maxCatalogCount);
                var availableIndex = 0;
                var unavailableIndex = 0;

                // Stable 3:1 mix keeps unavailable visible, while prioritizing buyable books.
                while (catalogBooks.Count < maxCatalogCount &&
                       (availableIndex < availableBooks.Count || unavailableIndex < unavailableBooks.Count))
                {
                    for (var i = 0; i < 3 && catalogBooks.Count < maxCatalogCount && availableIndex < availableBooks.Count; i++)
                    {
                        catalogBooks.Add(availableBooks[availableIndex++]);
                    }

                    if (catalogBooks.Count < maxCatalogCount && unavailableIndex < unavailableBooks.Count)
                    {
                        catalogBooks.Add(unavailableBooks[unavailableIndex++]);
                    }

                    if (availableIndex >= availableBooks.Count && unavailableIndex < unavailableBooks.Count)
                    {
                        while (catalogBooks.Count < maxCatalogCount && unavailableIndex < unavailableBooks.Count)
                        {
                            catalogBooks.Add(unavailableBooks[unavailableIndex++]);
                        }
                    }
                }

                ViewBag.CatalogBooks = catalogBooks;
                ViewBag.ImportedCount = importedCount;
                return View();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Home page catalog loading failed.");
                ViewBag.CatalogBooks = new List<Book>();
                ViewBag.ImportedCount = 0;
                TempData["HomeMsg"] = "Catalog is temporarily unavailable. Please try again later.";
                return View();
            }
        }

        private async Task ArchiveBadBooks()
        {
            var badBooks = await _context.Books
                .Where(b => b.IsActive && (b.Author == "Unknown Author" || b.Author == "Unknown" || b.Author == ""))
                .ToListAsync();

            if (badBooks.Any())
            {
                foreach (var b in badBooks)
                    b.IsActive = false;
                await _context.SaveChangesAsync();
                _logger.LogInformation("Archived {Count} books with missing author data", badBooks.Count);
            }
        }

        private static List<GoogleBookResult> GetFallbackFeaturedBooks()
        {
            return new List<GoogleBookResult>
            {
                new() { Id = "f-001", Title = "Atomic Habits", Authors = new List<string> { "James Clear" }, Description = "An easy and proven way to build good habits and break bad ones through tiny changes that deliver remarkable results.", ThumbnailUrl = "https://covers.openlibrary.org/b/isbn/0735211299-M.jpg", ISBN = "9780735211292", Category = "Self-Help" },
                new() { Id = "f-002", Title = "The Alchemist", Authors = new List<string> { "Paulo Coelho" }, Description = "A story about an Andalusian shepherd boy who travels to Egypt to find treasure and discover his personal legend.", ThumbnailUrl = "https://covers.openlibrary.org/b/isbn/0062315005-M.jpg", ISBN = "9780062315007", Category = "Fiction" },
                new() { Id = "f-003", Title = "Rich Dad Poor Dad", Authors = new List<string> { "Robert T. Kiyosaki" }, Description = "What the rich teach their kids about money that the poor and middle class do not.", ThumbnailUrl = "https://covers.openlibrary.org/b/isbn/1612680194-M.jpg", ISBN = "9781612680194", Category = "Business" },
                new() { Id = "f-004", Title = "Harry Potter and the Sorcerer's Stone", Authors = new List<string> { "J.K. Rowling" }, Description = "The first book in the beloved Harry Potter series about a young wizard discovering the magical world.", ThumbnailUrl = "https://covers.openlibrary.org/b/isbn/0590353403-M.jpg", ISBN = "9780590353403", Category = "Fiction" },
                new() { Id = "f-005", Title = "The Great Gatsby", Authors = new List<string> { "F. Scott Fitzgerald" }, Description = "A portrait of the Jazz Age and a cautionary tale about the American Dream set in the roaring twenties.", ThumbnailUrl = "https://covers.openlibrary.org/b/isbn/0743273567-M.jpg", ISBN = "9780743273565", Category = "Fiction" },
                new() { Id = "f-006", Title = "To Kill a Mockingbird", Authors = new List<string> { "Harper Lee" }, Description = "A timeless classic of modern American literature about racial injustice in the Deep South.", ThumbnailUrl = "https://covers.openlibrary.org/b/isbn/0061120081-M.jpg", ISBN = "9780061120084", Category = "Fiction" },
                new() { Id = "f-007", Title = "1984", Authors = new List<string> { "George Orwell" }, Description = "A dystopian novel set in a totalitarian society ruled by Big Brother, exploring themes of surveillance and control.", ThumbnailUrl = "https://covers.openlibrary.org/b/isbn/0451524934-M.jpg", ISBN = "9780451524935", Category = "Fiction" },
                new() { Id = "f-008", Title = "Sapiens: A Brief History of Humankind", Authors = new List<string> { "Yuval Noah Harari" }, Description = "A narrative of humanity's creation and evolution that explores how biology and history have defined us.", ThumbnailUrl = "https://covers.openlibrary.org/b/isbn/0062316117-M.jpg", ISBN = "9780062316110", Category = "Non-Fiction" },
                new() { Id = "f-009", Title = "The Little Prince", Authors = new List<string> { "Antoine de Saint-Exupéry" }, Description = "A poetic tale about a young prince who visits various planets in space, including Earth.", ThumbnailUrl = "https://covers.openlibrary.org/b/isbn/0156012197-M.jpg", ISBN = "9780156012195", Category = "Fiction" },
                new() { Id = "f-010", Title = "Think and Grow Rich", Authors = new List<string> { "Napoleon Hill" }, Description = "The landmark bestseller that has helped millions achieve their goals through 13 principles of success.", ThumbnailUrl = "https://covers.openlibrary.org/b/isbn/1585424331-M.jpg", ISBN = "9781585424337", Category = "Business" },
                new() { Id = "f-011", Title = "Educated: A Memoir", Authors = new List<string> { "Tara Westover" }, Description = "A memoir about a woman who grows up in a survivalist family and eventually earns a PhD from Cambridge.", ThumbnailUrl = "https://covers.openlibrary.org/b/isbn/0399590501-M.jpg", ISBN = "9780399590504", Category = "Non-Fiction" },
                new() { Id = "f-012", Title = "The Subtle Art of Not Giving a F*ck", Authors = new List<string> { "Mark Manson" }, Description = "A counterintuitive approach to living a good life by learning to focus on what truly matters.", ThumbnailUrl = "https://covers.openlibrary.org/b/isbn/0062457713-M.jpg", ISBN = "9780062457714", Category = "Self-Help" },
            };
        }

        public IActionResult Search(string q)
        {
            return RedirectToAction("Search", "Customer", new { q });
        }

        [HttpGet]
        public async Task<IActionResult> SearchGoogleBooksApi(string q)
        {
            if (string.IsNullOrWhiteSpace(q))
                return Json(new List<object>());

            var results = await _googleBooksService.SearchBooksAsync(q, 12);
            var mapped = results.Select(r => new
            {
                r.Title,
                Author = r.AuthorsDisplay,
                r.Description,
                r.ThumbnailUrl,
                r.Category
            });
            return Json(mapped);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddToCatalog(string title, string author, string? isbn, string description, string imageUrl, string category)
        {
            if (string.IsNullOrWhiteSpace(title))
            {
                TempData["HomeMsg"] = "Book title is required.";
                return RedirectToAction("Index");
            }

            title = Limit(title.Trim(), 100);
            author = Limit((author ?? "Unknown").Trim(), 100);
            isbn = Limit((isbn ?? string.Empty).Trim(), 20);
            description = Limit(description ?? string.Empty, 500);
            imageUrl = Limit(imageUrl ?? string.Empty, 200);
            category = Limit(category ?? "General", 50);

            if (string.IsNullOrWhiteSpace(isbn) || !HasMeaningfulDescription(description))
            {
                var resolved = await TryResolveBookMetadataAsync(title, author);
                if (string.IsNullOrWhiteSpace(isbn))
                    isbn = resolved.Isbn;
                if (!HasMeaningfulDescription(description))
                    description = resolved.Description;
            }

            if (string.IsNullOrWhiteSpace(isbn))
            {
                TempData["HomeMsg"] = "Unable to add this title without ISBN. Please try again or provide ISBN manually.";
                return RedirectToAction("Index");
            }

            if (!HasMeaningfulDescription(description))
                description = "No description available.";

            var exists = await _context.Books.AnyAsync(b => b.Title == title && b.Author == author && b.IsActive);
            if (exists)
            {
                TempData["HomeMsg"] = $"\"{title}\" is already in the catalog.";
                return RedirectToAction("Index");
            }

            var book = new Book
            {
                Title = title,
                Author = author,
                ISBN = isbn,
                Description = description,
                Price = 0,
                Stock = 0,
                Category = category,
                ImageUrl = imageUrl,
                PublishedDate = DateTime.Now
            };
            _context.Books.Add(book);
            await _context.SaveChangesAsync();

            var inventory = new Inventory
            {
                BookId = book.Id,
                Quantity = 0
            };
            _context.Inventory.Add(inventory);
            await _context.SaveChangesAsync();

            TempData["InventoryMsg"] = $"\"{book.Title}\" added to catalog! Set the price and starting stock below.";
            return RedirectToAction("InventoryManagement", "Admin");
        }

        [HttpGet]
        public async Task<IActionResult> GetCustomerNotifications()
        {
            var userIdStr = User.FindFirst("UserId")?.Value;
            if (!int.TryParse(userIdStr, out var userId))
                return Json(new { count = 0, notifications = new List<object>() });

            var notifications = new List<object>();

            var pendingOrders = await _context.Orders
                .Where(o => o.UserId == userId && o.IsActive && (o.ShippingStatus == "Pending" || o.ShippingStatus == "Processing"))
                .CountAsync();
            if (pendingOrders > 0)
                notifications.Add(new { icon = "order", message = $"You have {pendingOrders} order(s) in progress", type = "info", link = "/Customer/Orders", time = "Now" });

            var shippedOrders = await _context.Orders
                .Where(o => o.UserId == userId && o.IsActive && o.ShippingStatus == "Shipped")
                .CountAsync();
            if (shippedOrders > 0)
                notifications.Add(new { icon = "shipped", message = $"{shippedOrders} order(s) have been shipped!", type = "success", link = "/Customer/Orders", time = "Recent" });

            var deliveredOrders = await _context.Orders
                .Where(o => o.UserId == userId && o.IsActive && o.ShippingStatus == "Delivered" && o.OrderDate >= DateTime.UtcNow.AddDays(-7))
                .CountAsync();
            if (deliveredOrders > 0)
                notifications.Add(new { icon = "delivered", message = $"{deliveredOrders} order(s) delivered this week", type = "success", link = "/Customer/Orders", time = "This week" });

            var openTickets = await _context.SupportRequests
                .Where(t => t.UserId == userId && t.IsActive && (t.Status == "Open" || t.Status == "In Progress"))
                .CountAsync();
            if (openTickets > 0)
                notifications.Add(new { icon = "ticket", message = $"{openTickets} active support ticket(s)", type = "warning", link = "/Customer/Support", time = "Active" });

            var recentPayments = await _context.Payments
                .Where(p => p.IsActive && p.Order != null && p.Order.UserId == userId && p.PaymentStatus == "Pending")
                .CountAsync();
            if (recentPayments > 0)
                notifications.Add(new { icon = "payment", message = $"{recentPayments} payment(s) pending", type = "danger", link = "/Customer/PaymentHistory", time = "Pending" });

            return Json(new { count = notifications.Count, notifications });
        }

        public IActionResult Privacy()
        {
            return View();
        }

        public IActionResult Terms()
        {
            return View();
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }

        private static string Limit(string value, int maxLength)
        {
            if (string.IsNullOrEmpty(value))
                return string.Empty;

            return value.Length <= maxLength ? value : value[..maxLength];
        }

        private async Task BackfillMissingBookMetadataAsync()
        {
            var booksNeedingMetadata = await _context.Books
                .Where(b => b.IsActive && (
                    string.IsNullOrWhiteSpace(b.ISBN) ||
                    string.IsNullOrWhiteSpace(b.Description) ||
                    b.Description == "No description available."))
                .OrderByDescending(b => b.PublishedDate)
                .Take(120)
                .ToListAsync();

            if (!booksNeedingMetadata.Any()) return;

            foreach (var book in booksNeedingMetadata)
            {
                var resolved = await TryResolveBookMetadataAsync(book.Title, book.Author);
                if (string.IsNullOrWhiteSpace(book.ISBN) && !string.IsNullOrWhiteSpace(resolved.Isbn))
                {
                    book.ISBN = resolved.Isbn;
                }
                if (!HasMeaningfulDescription(book.Description) && HasMeaningfulDescription(resolved.Description))
                {
                    book.Description = resolved.Description;
                }
            }

            await _context.SaveChangesAsync();
        }

        private async Task EnsurePurchasableCatalogStockAsync()
        {
            const int minimumAvailableBooks = 24;
            var availableCount = await _context.Books.CountAsync(b => b.IsActive && b.Stock > 0);
            if (availableCount >= minimumAvailableBooks)
                return;

            var needed = minimumAvailableBooks - availableCount;
            var rng = new Random();

            var candidates = await _context.Books
                .Where(b => b.IsActive && b.Stock <= 0)
                .OrderByDescending(b => b.PublishedDate)
                .ThenByDescending(b => b.Id)
                .Take(needed)
                .ToListAsync();

            if (candidates.Count == 0)
                return;

            var candidateIds = candidates.Select(b => b.Id).ToList();
            var inventoryRows = await _context.Inventory
                .Where(i => candidateIds.Contains(i.BookId))
                .ToDictionaryAsync(i => i.BookId);

            foreach (var book in candidates)
            {
                var starterStock = rng.Next(8, 21);
                book.Stock = starterStock;

                if (inventoryRows.TryGetValue(book.Id, out var inventory))
                {
                    inventory.Quantity = starterStock;
                    inventory.LastUpdated = DateTime.UtcNow;
                }
                else
                {
                    _context.Inventory.Add(new Inventory
                    {
                        BookId = book.Id,
                        Quantity = starterStock,
                        LowStockThreshold = 5,
                        LastUpdated = DateTime.UtcNow
                    });
                }
            }

            await _context.SaveChangesAsync();
            _logger.LogInformation("Assigned starter stock to {Count} books for homepage availability.", candidates.Count);
        }

        private async Task<(string Isbn, string Description)> TryResolveBookMetadataAsync(string title, string author)
        {
            var safeTitle = Limit((title ?? string.Empty).Trim(), 100);
            var safeAuthor = Limit((author ?? string.Empty).Trim(), 100);
            if (string.IsNullOrWhiteSpace(safeTitle)) return (string.Empty, string.Empty);

            var queries = new List<string>
            {
                $"intitle:{safeTitle} inauthor:{safeAuthor}",
                $"intitle:{safeTitle}"
            };

            foreach (var q in queries)
            {
                var results = await _googleBooksService.SearchBooksAsync(q, 10);
                var match = results.FirstOrDefault(r =>
                    !string.IsNullOrWhiteSpace(r.ISBN) &&
                    string.Equals((r.Title ?? string.Empty).Trim(), safeTitle, StringComparison.OrdinalIgnoreCase))
                    ?? results.FirstOrDefault(r => !string.IsNullOrWhiteSpace(r.ISBN));

                if (match != null)
                {
                    var resolvedDescription = Limit(match.Description ?? string.Empty, 500);
                    return (Limit(match.ISBN.Trim(), 20), resolvedDescription);
                }
            }

            return (string.Empty, string.Empty);
        }

        private static bool HasMeaningfulDescription(string? description)
        {
            if (string.IsNullOrWhiteSpace(description))
                return false;

            var value = description.Trim();
            return !string.Equals(value, "No description available.", StringComparison.OrdinalIgnoreCase);
        }
    }
}
