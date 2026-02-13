using Microsoft.AspNetCore.Mvc;

namespace BookEase.Controllers
{
    public class BookController : Controller
    {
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
            // In a real application, you would fetch book details from database
            return View();
        }
    }
}
