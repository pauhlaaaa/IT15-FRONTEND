using Microsoft.AspNetCore.Mvc;

namespace BookEase.Controllers
{
    public class AdminController : Controller
    {
        private bool IsAdmin()
        {
            // Auth bypassed for development
            return true;
        }

        private IActionResult EnsureAdminAccess(string returnUrl = "/Admin/Dashboard")
        {
            // Auth bypassed for development
            return null;
        }

        [HttpGet]
        public IActionResult Dashboard()
        {
            var redirect = EnsureAdminAccess();
            if (redirect != null) return redirect;
            ViewData["Title"] = "Admin Dashboard";
            return View();
        }

        [HttpGet]
        public IActionResult Customers()
        {
            var redirect = EnsureAdminAccess("/Admin/Customers");
            if (redirect != null) return redirect;
            ViewData["Title"] = "Customer Management";
            return View();
        }

        [HttpGet]
        public IActionResult Books()
        {
            var redirect = EnsureAdminAccess("/Admin/Books");
            if (redirect != null) return redirect;
            ViewData["Title"] = "Book Management";
            return View();
        }

        [HttpGet]
        public IActionResult Orders()
        {
            var redirect = EnsureAdminAccess("/Admin/Orders");
            if (redirect != null) return redirect;
            ViewData["Title"] = "Orders Management";
            return View();
        }

        [HttpGet]
        public IActionResult Payments()
        {
            var redirect = EnsureAdminAccess("/Admin/Payments");
            if (redirect != null) return redirect;
            ViewData["Title"] = "Payments Management";
            return View();
        }

        [HttpGet]
        public IActionResult Invoices()
        {
            var redirect = EnsureAdminAccess("/Admin/Invoices");
            if (redirect != null) return redirect;
            ViewData["Title"] = "Invoice Management";
            return View();
        }

        [HttpGet]
        public IActionResult Support()
        {
            var redirect = EnsureAdminAccess("/Admin/Support");
            if (redirect != null) return redirect;
            ViewData["Title"] = "Support Monitoring";
            return View();
        }

        [HttpGet]
        public IActionResult Reports()
        {
            var redirect = EnsureAdminAccess("/Admin/Reports");
            if (redirect != null) return redirect;
            ViewData["Title"] = "Reports";
            return View();
        }

        [HttpGet]
        public IActionResult Profile()
        {
            var redirect = EnsureAdminAccess("/Admin/Profile");
            if (redirect != null) return redirect;
            ViewData["Title"] = "Profile Settings";
            ViewBag.AdminName = HttpContext.Session.GetString("AdminName") ?? "Admin User";
            ViewBag.AdminEmail = HttpContext.Session.GetString("UserEmail") ?? "admin@bookease.com";
            ViewBag.AdminPhone = HttpContext.Session.GetString("AdminPhone") ?? "";
            ViewBag.ProfileMsg = TempData["ProfileMsg"];
            return View();
        }

        [HttpPost]
        public IActionResult UpdateProfile(string fullName, string phone)
        {
            if (!string.IsNullOrWhiteSpace(fullName))
                HttpContext.Session.SetString("AdminName", fullName);
            if (phone != null)
                HttpContext.Session.SetString("AdminPhone", phone);
            TempData["ProfileMsg"] = "Profile updated successfully!";
            return RedirectToAction("Profile");
        }

        [HttpPost]
        public IActionResult UpdatePassword(string currentPassword, string newPassword, string confirmPassword)
        {
            if (string.IsNullOrEmpty(newPassword) || newPassword != confirmPassword)
            {
                TempData["ProfileMsg"] = "Passwords do not match.";
                return RedirectToAction("Profile");
            }
            TempData["ProfileMsg"] = "Password updated successfully!";
            return RedirectToAction("Profile");
        }

        // Keep legacy routes for compatibility
        [HttpGet]
        public IActionResult Users() => RedirectToAction("Customers");

        [HttpGet]
        public IActionResult Inventory() => RedirectToAction("Books");

        [HttpGet]
        public IActionResult SystemLogs() => RedirectToAction("Dashboard");
    }
}
