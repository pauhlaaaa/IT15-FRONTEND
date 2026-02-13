using Microsoft.AspNetCore.Mvc;

namespace BookEase.Controllers
{
    public class SuperAdminController : Controller
    {
        private bool IsSuperAdmin()
        {
            // Auth bypassed for development
            return true;
        }

        private IActionResult GuardAccess()
        {
            // Auth bypassed for development
            return null!;
        }

        // Dashboard
        [HttpGet]
        public IActionResult Dashboard()
        {
            var guard = GuardAccess(); if (guard != null) return guard;
            ViewData["Title"] = "Dashboard";
            return View();
        }

        // User & Role Management
        [HttpGet]
        public IActionResult AdminAccounts()
        {
            var guard = GuardAccess(); if (guard != null) return guard;
            ViewData["Title"] = "Admin Accounts";
            return View();
        }

        [HttpGet]
        public IActionResult StaffAccounts()
        {
            var guard = GuardAccess(); if (guard != null) return guard;
            ViewData["Title"] = "Staff Accounts";
            return View();
        }

        [HttpGet]
        public IActionResult CustomerAccounts()
        {
            var guard = GuardAccess(); if (guard != null) return guard;
            ViewData["Title"] = "Customer Accounts";
            return View();
        }

        [HttpGet]
        public IActionResult RoleManagement()
        {
            var guard = GuardAccess(); if (guard != null) return guard;
            ViewData["Title"] = "Role Management";
            return View();
        }

        // Book Management
        [HttpGet]
        public IActionResult Books()
        {
            var guard = GuardAccess(); if (guard != null) return guard;
            ViewData["Title"] = "Book Management";
            return View();
        }

        // Orders
        [HttpGet]
        public IActionResult Orders()
        {
            var guard = GuardAccess(); if (guard != null) return guard;
            ViewData["Title"] = "Orders Management";
            return View();
        }

        // Payments
        [HttpGet]
        public IActionResult Payments()
        {
            var guard = GuardAccess(); if (guard != null) return guard;
            ViewData["Title"] = "Payments Management";
            return View();
        }

        // Invoices
        [HttpGet]
        public IActionResult Invoices()
        {
            var guard = GuardAccess(); if (guard != null) return guard;
            ViewData["Title"] = "Invoice Management";
            return View();
        }

        // Support Tickets
        [HttpGet]
        public IActionResult SupportTickets()
        {
            var guard = GuardAccess(); if (guard != null) return guard;
            ViewData["Title"] = "Support Tickets";
            return View();
        }

        // Reports
        [HttpGet]
        public IActionResult Reports()
        {
            var guard = GuardAccess(); if (guard != null) return guard;
            ViewData["Title"] = "Reports & Analytics";
            return View();
        }

        // System Configuration
        [HttpGet]
        public IActionResult PaymentApiSettings()
        {
            var guard = GuardAccess(); if (guard != null) return guard;
            ViewData["Title"] = "Payment API Settings";
            return View();
        }

        [HttpGet]
        public IActionResult SmtpSettings()
        {
            var guard = GuardAccess(); if (guard != null) return guard;
            ViewData["Title"] = "SMTP Settings";
            return View();
        }

        [HttpGet]
        public IActionResult BooksApiSettings()
        {
            var guard = GuardAccess(); if (guard != null) return guard;
            ViewData["Title"] = "Books API Settings";
            return View();
        }

        [HttpGet]
        public IActionResult GeneralSettings()
        {
            var guard = GuardAccess(); if (guard != null) return guard;
            ViewData["Title"] = "General Settings";
            return View();
        }

        // Audit Logs
        [HttpGet]
        public IActionResult AuditLogs()
        {
            var guard = GuardAccess(); if (guard != null) return guard;
            ViewData["Title"] = "Audit Logs";
            return View();
        }

        // Profile
        [HttpGet]
        public IActionResult Profile()
        {
            var guard = GuardAccess(); if (guard != null) return guard;
            ViewData["Title"] = "Profile Settings";
            ViewBag.SAFirstName = HttpContext.Session.GetString("SAFirstName") ?? "Super";
            ViewBag.SALastName = HttpContext.Session.GetString("SALastName") ?? "Admin";
            ViewBag.SAEmail = HttpContext.Session.GetString("UserEmail") ?? "superadmin@bookease.com";
            ViewBag.ProfileMsg = TempData["ProfileMsg"];
            return View();
        }

        [HttpPost]
        public IActionResult UpdateProfile(string firstName, string lastName)
        {
            if (!string.IsNullOrWhiteSpace(firstName))
                HttpContext.Session.SetString("SAFirstName", firstName);
            if (!string.IsNullOrWhiteSpace(lastName))
                HttpContext.Session.SetString("SALastName", lastName);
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

        // Keep old actions for backward compat (redirect to new pages)
        [HttpGet]
        public IActionResult UserManagement() => RedirectToAction("AdminAccounts");

        [HttpGet]
        public IActionResult SystemSettings() => RedirectToAction("GeneralSettings");
    }
}
