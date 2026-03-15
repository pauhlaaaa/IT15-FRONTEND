using System.Text.Json;
using BookEase.Models;
using Microsoft.Extensions.Caching.Memory;

namespace BookEase.Services
{
    public interface IGoogleBooksService
    {
        Task<List<GoogleBookResult>> SearchBooksAsync(string query, int maxResults = 20);
    }

    public class GoogleBooksService : IGoogleBooksService
    {
        private readonly HttpClient _httpClient;
        private readonly ILogger<GoogleBooksService> _logger;
        private readonly IMemoryCache _cache;
        private readonly string? _apiKey;
        private const string BaseUrl = "https://www.googleapis.com/books/v1/volumes";
        private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(30);
        private static readonly SemaphoreSlim _throttle = new(1, 1);
        private static DateTime _lastRequestTime = DateTime.MinValue;
        private static bool _rateLimited = false;
        private static DateTime _rateLimitedUntil = DateTime.MinValue;

        public GoogleBooksService(HttpClient httpClient, ILogger<GoogleBooksService> logger,
            IMemoryCache cache, IConfiguration configuration)
        {
            _httpClient = httpClient;
            _logger = logger;
            _cache = cache;
            _apiKey = configuration["GoogleBooks:ApiKey"];
        }

        public async Task<List<GoogleBookResult>> SearchBooksAsync(string query, int maxResults = 20)
        {
            if (string.IsNullOrWhiteSpace(query))
                return new List<GoogleBookResult>();

            var cacheKey = $"gbooks_{query}_{maxResults}";
            if (_cache.TryGetValue(cacheKey, out List<GoogleBookResult>? cached) && cached != null && cached.Count > 0)
                return cached;

            // Skip API call if recently rate limited (back off for 5 minutes)
            if (_rateLimited && DateTime.UtcNow < _rateLimitedUntil)
            {
                _logger.LogWarning("Skipping Google Books API (rate limited until {Until}), using fallback", _rateLimitedUntil);
                return GetFallbackBooks(query, maxResults);
            }

            try
            {
                var encodedQuery = Uri.EscapeDataString(query);
                var url = $"{BaseUrl}?q={encodedQuery}&maxResults={maxResults}&printType=books";

                if (!string.IsNullOrWhiteSpace(_apiKey))
                    url += $"&key={_apiKey}";

                await _throttle.WaitAsync();
                try
                {
                    var elapsed = DateTime.UtcNow - _lastRequestTime;
                    if (elapsed.TotalMilliseconds < 500)
                        await Task.Delay(500 - (int)elapsed.TotalMilliseconds);

                    _logger.LogInformation("Searching Google Books API: {Query}", query);

                    var response = await _httpClient.GetAsync(url);

                    if ((int)response.StatusCode == 429)
                    {
                        _logger.LogWarning("Rate limited by Google Books API for: {Query}, backing off 5 minutes", query);
                        _rateLimited = true;
                        _rateLimitedUntil = DateTime.UtcNow.AddMinutes(5);
                        return GetFallbackBooks(query, maxResults);
                    }

                    _lastRequestTime = DateTime.UtcNow;
                    _rateLimited = false;

                    response.EnsureSuccessStatusCode();

                    var json = await response.Content.ReadAsStringAsync();
                    var apiResponse = JsonSerializer.Deserialize<GoogleBooksApiResponse>(json, new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    });

                    if (apiResponse?.Items == null || apiResponse.Items.Count == 0)
                    {
                        _logger.LogInformation("No results found for query: {Query}", query);
                        return GetFallbackBooks(query, maxResults);
                    }

                    var books = apiResponse.Items
                        .Where(item => item.VolumeInfo != null)
                        .Select(item => MapToGoogleBookResult(item))
                        .ToList();

                    _logger.LogInformation("Found {Count} books for query: {Query}", books.Count, query);
                    _cache.Set(cacheKey, books, CacheDuration);
                    return books;
                }
                finally
                {
                    _throttle.Release();
                }
            }
            catch (HttpRequestException ex)
            {
                _logger.LogError(ex, "HTTP error calling Google Books API for query: {Query}", query);
                return GetFallbackBooks(query, maxResults);
            }
            catch (JsonException ex)
            {
                _logger.LogError(ex, "JSON deserialization error for query: {Query}", query);
                return GetFallbackBooks(query, maxResults);
            }
        }

        private List<GoogleBookResult> GetFallbackBooks(string query, int maxResults)
        {
            var all = GetAllFallbackBooks();
            var q = query.ToLowerInvariant();

            // Try to filter by query relevance
            var filtered = all.Where(b =>
                b.Title.ToLowerInvariant().Contains(q) ||
                b.AuthorsDisplay.ToLowerInvariant().Contains(q) ||
                b.Category.ToLowerInvariant().Contains(q) ||
                q.Split(' ').Any(w => w.Length > 2 && (b.Title.ToLowerInvariant().Contains(w) || b.AuthorsDisplay.ToLowerInvariant().Contains(w)))
            ).ToList();

            if (filtered.Count == 0)
                filtered = all;

            return filtered.Take(maxResults).ToList();
        }

        private static List<GoogleBookResult> GetAllFallbackBooks()
        {
            return new List<GoogleBookResult>
            {
                new() { Id = "fb-001", Title = "Noli Me Tangere", Authors = new List<string> { "José Rizal" }, Description = "A novel by the national hero of the Philippines depicting the corruption of Spanish colonial rule.", ThumbnailUrl = "https://covers.openlibrary.org/b/isbn/9789710824137-M.jpg", PublishedDate = "1887", Category = "Fiction", Publisher = "Berliner Buchdruckerei", PageCount = 464, ISBN = "9789710824137" },
                new() { Id = "fb-002", Title = "El Filibusterismo", Authors = new List<string> { "José Rizal" }, Description = "The sequel to Noli Me Tangere, exploring the dark side of colonial rule in the Philippines.", ThumbnailUrl = "https://covers.openlibrary.org/b/isbn/9789710824144-M.jpg", PublishedDate = "1891", Category = "Fiction", Publisher = "Ghent", PageCount = 302, ISBN = "9789710824144" },
                new() { Id = "fb-003", Title = "The Little Prince", Authors = new List<string> { "Antoine de Saint-Exupéry" }, Description = "A poetic tale about a young prince who visits various planets in space, including Earth.", ThumbnailUrl = "https://covers.openlibrary.org/b/isbn/0156012197-M.jpg", PublishedDate = "1943", Category = "Fiction", Publisher = "Reynal & Hitchcock", PageCount = 96, ISBN = "0156012197" },
                new() { Id = "fb-004", Title = "The Alchemist", Authors = new List<string> { "Paulo Coelho" }, Description = "A story about an Andalusian shepherd boy who travels to Egypt to find treasure and discover his personal legend.", ThumbnailUrl = "https://covers.openlibrary.org/b/isbn/0062315005-M.jpg", PublishedDate = "1988", Category = "Fiction", Publisher = "HarperOne", PageCount = 197, ISBN = "0062315005" },
                new() { Id = "fb-005", Title = "Atomic Habits", Authors = new List<string> { "James Clear" }, Description = "An easy and proven way to build good habits and break bad ones through tiny changes.", ThumbnailUrl = "https://covers.openlibrary.org/b/isbn/0735211299-M.jpg", PublishedDate = "2018", Category = "Self-Help", Publisher = "Avery", PageCount = 320, ISBN = "0735211299" },
                new() { Id = "fb-006", Title = "Rich Dad Poor Dad", Authors = new List<string> { "Robert T. Kiyosaki" }, Description = "What the rich teach their kids about money that the poor and middle class do not.", ThumbnailUrl = "https://covers.openlibrary.org/b/isbn/1612680194-M.jpg", PublishedDate = "1997", Category = "Business", Publisher = "Plata Publishing", PageCount = 336, ISBN = "1612680194" },
                new() { Id = "fb-007", Title = "Think and Grow Rich", Authors = new List<string> { "Napoleon Hill" }, Description = "The landmark bestseller that has helped millions achieve their goals through 13 principles of success.", ThumbnailUrl = "https://covers.openlibrary.org/b/isbn/1585424331-M.jpg", PublishedDate = "1937", Category = "Business", Publisher = "TarcherPerigee", PageCount = 320, ISBN = "1585424331" },
                new() { Id = "fb-008", Title = "Sapiens: A Brief History of Humankind", Authors = new List<string> { "Yuval Noah Harari" }, Description = "A narrative of humanity's creation and evolution that explores how biology and history have defined us.", ThumbnailUrl = "https://covers.openlibrary.org/b/isbn/0062316117-M.jpg", PublishedDate = "2015", Category = "Non-Fiction", Publisher = "Harper", PageCount = 464, ISBN = "0062316117" },
                new() { Id = "fb-009", Title = "The Art of War", Authors = new List<string> { "Sun Tzu" }, Description = "An ancient Chinese military treatise that has become the most influential strategy text in warfare and business.", ThumbnailUrl = "https://covers.openlibrary.org/b/isbn/1599869772-M.jpg", PublishedDate = "5th century BC", Category = "Non-Fiction", Publisher = "Filiquarian Publishing", PageCount = 68, ISBN = "1599869772" },
                new() { Id = "fb-010", Title = "How to Win Friends and Influence People", Authors = new List<string> { "Dale Carnegie" }, Description = "The timeless bestseller on interpersonal skills and human relations for achieving success.", ThumbnailUrl = "https://covers.openlibrary.org/b/isbn/0671027034-M.jpg", PublishedDate = "1936", Category = "Self-Help", Publisher = "Simon & Schuster", PageCount = 288, ISBN = "0671027034" },
                new() { Id = "fb-011", Title = "Florante at Laura", Authors = new List<string> { "Francisco Balagtas" }, Description = "A classic Filipino literary masterpiece written in verse, exploring themes of love and patriotism.", ThumbnailUrl = "https://covers.openlibrary.org/b/isbn/9710117025-M.jpg", PublishedDate = "1838", Category = "Fiction", Publisher = "Philippine Publisher", PageCount = 120, ISBN = "9710117025" },
                new() { Id = "fb-012", Title = "The 48 Laws of Power", Authors = new List<string> { "Robert Greene" }, Description = "A guide to understanding and wielding power, drawing on historical examples from ancient to modern times.", ThumbnailUrl = "https://covers.openlibrary.org/b/isbn/0140280197-M.jpg", PublishedDate = "1998", Category = "Self-Help", Publisher = "Penguin Books", PageCount = 452, ISBN = "0140280197" },
                new() { Id = "fb-013", Title = "To Kill a Mockingbird", Authors = new List<string> { "Harper Lee" }, Description = "A timeless classic of modern American literature about racial injustice in the Deep South.", ThumbnailUrl = "https://covers.openlibrary.org/b/isbn/0061120081-M.jpg", PublishedDate = "1960", Category = "Fiction", Publisher = "Harper Perennial", PageCount = 336, ISBN = "0061120081" },
                new() { Id = "fb-014", Title = "1984", Authors = new List<string> { "George Orwell" }, Description = "A dystopian novel set in a totalitarian society ruled by Big Brother, exploring themes of surveillance and control.", ThumbnailUrl = "https://covers.openlibrary.org/b/isbn/0451524934-M.jpg", PublishedDate = "1949", Category = "Fiction", Publisher = "Signet Classic", PageCount = 328, ISBN = "0451524934" },
                new() { Id = "fb-015", Title = "The Great Gatsby", Authors = new List<string> { "F. Scott Fitzgerald" }, Description = "A portrait of the Jazz Age and a cautionary tale about the American Dream set in the roaring twenties.", ThumbnailUrl = "https://covers.openlibrary.org/b/isbn/0743273567-M.jpg", PublishedDate = "1925", Category = "Fiction", Publisher = "Scribner", PageCount = 180, ISBN = "0743273567" },
                new() { Id = "fb-016", Title = "Harry Potter and the Sorcerer's Stone", Authors = new List<string> { "J.K. Rowling" }, Description = "The first book in the beloved Harry Potter series about a young wizard discovering the magical world.", ThumbnailUrl = "https://covers.openlibrary.org/b/isbn/0590353403-M.jpg", PublishedDate = "1997", Category = "Fiction", Publisher = "Scholastic", PageCount = 309, ISBN = "0590353403" },
                new() { Id = "fb-017", Title = "The Lean Startup", Authors = new List<string> { "Eric Ries" }, Description = "How today's entrepreneurs use continuous innovation to create radically successful businesses.", ThumbnailUrl = "https://covers.openlibrary.org/b/isbn/0307887898-M.jpg", PublishedDate = "2011", Category = "Business", Publisher = "Crown Business", PageCount = 336, ISBN = "0307887898" },
                new() { Id = "fb-018", Title = "Educated: A Memoir", Authors = new List<string> { "Tara Westover" }, Description = "A memoir about a woman who grows up in a survivalist family and eventually earns a PhD from Cambridge.", ThumbnailUrl = "https://covers.openlibrary.org/b/isbn/0399590501-M.jpg", PublishedDate = "2018", Category = "Non-Fiction", Publisher = "Random House", PageCount = 352, ISBN = "0399590501" },
                new() { Id = "fb-019", Title = "The Subtle Art of Not Giving a F*ck", Authors = new List<string> { "Mark Manson" }, Description = "A counterintuitive approach to living a good life by learning to focus on what truly matters.", ThumbnailUrl = "https://covers.openlibrary.org/b/isbn/0062457713-M.jpg", PublishedDate = "2016", Category = "Self-Help", Publisher = "Harper", PageCount = 224, ISBN = "0062457713" },
                new() { Id = "fb-020", Title = "Introduction to Algorithms", Authors = new List<string> { "Thomas H. Cormen" }, Description = "A comprehensive textbook covering a broad range of algorithms in depth used worldwide in universities.", ThumbnailUrl = "https://covers.openlibrary.org/b/isbn/0262033844-M.jpg", PublishedDate = "2009", Category = "Academic", Publisher = "MIT Press", PageCount = 1312, ISBN = "0262033844" },
            };
        }

        private static GoogleBookResult MapToGoogleBookResult(GoogleBooksApiItem item)
        {
            var vol = item.VolumeInfo!;

            var thumbnailUrl = vol.ImageLinks?.Thumbnail
                            ?? vol.ImageLinks?.SmallThumbnail
                            ?? string.Empty;

            if (thumbnailUrl.StartsWith("http://"))
                thumbnailUrl = "https://" + thumbnailUrl[7..];

            var isbn = vol.IndustryIdentifiers?
                           .FirstOrDefault(i => i.Type == "ISBN_13")?.Identifier
                       ?? vol.IndustryIdentifiers?
                           .FirstOrDefault(i => i.Type == "ISBN_10")?.Identifier
                       ?? string.Empty;

            return new GoogleBookResult
            {
                Id = item.Id,
                Title = vol.Title ?? "Untitled",
                Authors = vol.Authors ?? new List<string>(),
                Description = TruncateDescription(vol.Description, 500),
                ThumbnailUrl = thumbnailUrl,
                PublishedDate = vol.PublishedDate ?? "Unknown",
                Category = vol.Categories?.FirstOrDefault() ?? "General",
                Publisher = vol.Publisher ?? "Unknown Publisher",
                PageCount = vol.PageCount,
                InfoLink = vol.InfoLink ?? string.Empty,
                ISBN = isbn
            };
        }

        private static string TruncateDescription(string? description, int maxLength)
        {
            if (string.IsNullOrEmpty(description))
                return "No description available.";

            if (description.Length <= maxLength)
                return description;

            return description[..maxLength].TrimEnd() + "...";
        }
    }
}
