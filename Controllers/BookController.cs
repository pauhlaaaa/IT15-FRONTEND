using BookEase.Services;
using Microsoft.AspNetCore.Mvc;

namespace BookEase.Controllers
{
    public class BookController : Controller
    {
        private readonly IGoogleBooksService _googleBooksService;

        public BookController(IGoogleBooksService googleBooksService)
        {
            _googleBooksService = googleBooksService;
        }

        [HttpGet]
        public IActionResult Catalog()
        {
            ViewData["Title"] = "Book Catalog - BookEase";
            return View();
        }

        [HttpGet]
        public IActionResult Details(int id)
        {
            ViewData["Title"] = "Book Details - BookEase";
            return View();
        }

        /// <summary>
        /// API endpoint to search Google Books. Called via AJAX from the Catalog page.
        /// GET /api/books/search?q=harry+potter
        /// </summary>
        [HttpGet("/api/books/search")]
        public async Task<IActionResult> SearchGoogleBooks([FromQuery] string q, [FromQuery] int maxResults = 20)
        {
            if (string.IsNullOrWhiteSpace(q))
                return BadRequest(new { message = "Search query is required." });

            var results = await _googleBooksService.SearchBooksAsync(q, maxResults);
            return Ok(results);
        }
    }
}
