using Microsoft.AspNetCore.Mvc;

namespace BookEase.Controllers
{
    public class StaffController : Controller
    {
        private bool IsStaff()
        {
            // Auth bypassed for development
            return true;
        }

        private IActionResult EnsureStaffAccess(string returnUrl = "/Staff/Dashboard")
        {
            // Auth bypassed for development
            return null;
        }

        [HttpGet]
        public IActionResult Dashboard()
        {
            var redirect = EnsureStaffAccess();
            if (redirect != null) return redirect;
            ViewData["Title"] = "Staff Dashboard";
            return View();
        }

        [HttpGet]
        public IActionResult SupportTickets()
        {
            var redirect = EnsureStaffAccess("/Staff/SupportTickets");
            if (redirect != null) return redirect;
            ViewData["Title"] = "Support Tickets";
            return View();
        }

        [HttpGet]
        public IActionResult Customers()
        {
            var redirect = EnsureStaffAccess("/Staff/Customers");
            if (redirect != null) return redirect;
            ViewData["Title"] = "Customer Accounts";
            return View();
        }

        [HttpGet]
        public IActionResult Orders()
        {
            var redirect = EnsureStaffAccess("/Staff/Orders");
            if (redirect != null) return redirect;
            ViewData["Title"] = "Order Inquiry";
            return View();
        }

        [HttpGet]
        public IActionResult Invoices()
        {
            var redirect = EnsureStaffAccess("/Staff/Invoices");
            if (redirect != null) return redirect;
            ViewData["Title"] = "Invoice Inquiry";
            return View();
        }

        [HttpGet]
        public IActionResult Reports()
        {
            var redirect = EnsureStaffAccess("/Staff/Reports");
            if (redirect != null) return redirect;
            ViewData["Title"] = "Reports";
            return View();
        }

        [HttpGet]
        public IActionResult Profile()
        {
            var redirect = EnsureStaffAccess("/Staff/Profile");
            if (redirect != null) return redirect;
            ViewData["Title"] = "Profile Settings";
            return View();
        }

        // Legacy redirects
        [HttpGet]
        public IActionResult Books() => RedirectToAction("SupportTickets");

        [HttpGet]
        public IActionResult Inventory() => RedirectToAction("SupportTickets");

        [HttpGet]
        public IActionResult TicketDetails(int id)
        {
            var redirect = EnsureStaffAccess("/Staff/TicketDetails");
            if (redirect != null) return redirect;
            ViewData["Title"] = "Ticket Details";
            return View("SupportTickets");
        }
    }
}
