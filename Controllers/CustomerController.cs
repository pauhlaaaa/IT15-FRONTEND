using Microsoft.AspNetCore.Mvc;

namespace BookEase.Controllers
{
    public class CustomerController : Controller
    {
        // Simple session-based profile storage for demo
        private void EnsureProfileDefaults()
        {
            if (string.IsNullOrEmpty(HttpContext.Session.GetString("ProfileName")))
                HttpContext.Session.SetString("ProfileName", "Customer User");
            if (string.IsNullOrEmpty(HttpContext.Session.GetString("ProfileEmail")))
                HttpContext.Session.SetString("ProfileEmail", HttpContext.Session.GetString("UserEmail") ?? "customer@bookease.com");
            if (string.IsNullOrEmpty(HttpContext.Session.GetString("ProfilePhone")))
                HttpContext.Session.SetString("ProfilePhone", "+63 912 345 6789");
            if (string.IsNullOrEmpty(HttpContext.Session.GetString("ProfileAddress")))
                HttpContext.Session.SetString("ProfileAddress", "123 Rizal Avenue, Manila 1004");
        }

        [HttpGet]
        public IActionResult Account()
        {
            EnsureProfileDefaults();
            ViewData["Title"] = "Account Overview";
            ViewData["ActiveMenu"] = "overview";
            ViewBag.ProfileName = HttpContext.Session.GetString("ProfileName");
            ViewBag.ProfileEmail = HttpContext.Session.GetString("ProfileEmail");
            ViewBag.ProfilePhone = HttpContext.Session.GetString("ProfilePhone");
            ViewBag.ProfileAddress = HttpContext.Session.GetString("ProfileAddress");
            ViewBag.ProfileUpdated = TempData["ProfileUpdated"];
            ViewBag.ProfileDeleted = TempData["ProfileDeleted"];
            return View();
        }

        [HttpPost]
        public IActionResult UpdateProfile(string fullName, string email, string phone, string address)
        {
            if (!string.IsNullOrWhiteSpace(fullName))
                HttpContext.Session.SetString("ProfileName", fullName);
            if (!string.IsNullOrWhiteSpace(email))
                HttpContext.Session.SetString("ProfileEmail", email);
            if (!string.IsNullOrWhiteSpace(phone))
                HttpContext.Session.SetString("ProfilePhone", phone);
            if (!string.IsNullOrWhiteSpace(address))
                HttpContext.Session.SetString("ProfileAddress", address);

            TempData["ProfileUpdated"] = "true";
            return RedirectToAction("Account");
        }

        [HttpPost]
        public IActionResult DeleteProfile()
        {
            HttpContext.Session.Remove("ProfileName");
            HttpContext.Session.Remove("ProfileEmail");
            HttpContext.Session.Remove("ProfilePhone");
            HttpContext.Session.Remove("ProfileAddress");
            // Re-set defaults
            TempData["ProfileDeleted"] = "true";
            return RedirectToAction("Account");
        }

        [HttpGet]
        public IActionResult Orders() { ViewData["Title"] = "My Orders"; ViewData["ActiveMenu"] = "orders"; return View(); }

        [HttpGet]
        public IActionResult OrderDetails(string id) { ViewData["Title"] = "Order Details"; ViewData["ActiveMenu"] = "orders"; ViewBag.OrderId = id ?? "ORD-2026-1842"; return View(); }

        [HttpGet]
        public IActionResult Invoices() { ViewData["Title"] = "My Invoices"; ViewData["ActiveMenu"] = "invoices"; return View(); }

        [HttpGet]
        public IActionResult PaymentHistory() { ViewData["Title"] = "Payment History"; ViewData["ActiveMenu"] = "payments"; return View(); }

        // ── Address Management (session-based JSON storage) ──
        private List<Dictionary<string, string>> GetAddresses()
        {
            var json = HttpContext.Session.GetString("Addresses");
            if (string.IsNullOrEmpty(json))
            {
                // Seed default addresses
                var defaults = new List<Dictionary<string, string>> {
                    new() { ["id"] = "1", ["label"] = "Home", ["address"] = "123 Main Street, Barangay San Antonio, Quezon City, Metro Manila 1105", ["phone"] = "+63 912 345 6789", ["isDefault"] = "true" },
                    new() { ["id"] = "2", ["label"] = "Office", ["address"] = "456 Ayala Avenue, Makati City, Metro Manila 1226", ["phone"] = "+63 917 654 3210", ["isDefault"] = "false" },
                    new() { ["id"] = "3", ["label"] = "School", ["address"] = "789 University Avenue, Diliman, Quezon City, Metro Manila 1101", ["phone"] = "+63 918 111 2233", ["isDefault"] = "false" },
                };
                HttpContext.Session.SetString("Addresses", System.Text.Json.JsonSerializer.Serialize(defaults));
                return defaults;
            }
            return System.Text.Json.JsonSerializer.Deserialize<List<Dictionary<string, string>>>(json) ?? new();
        }

        private void SaveAddresses(List<Dictionary<string, string>> addresses)
        {
            HttpContext.Session.SetString("Addresses", System.Text.Json.JsonSerializer.Serialize(addresses));
        }

        [HttpGet]
        public IActionResult Addresses()
        {
            ViewData["Title"] = "Saved Addresses";
            ViewData["ActiveMenu"] = "addresses";
            ViewBag.Addresses = GetAddresses();
            ViewBag.AddressMsg = TempData["AddressMsg"];
            return View();
        }

        [HttpPost]
        public IActionResult SaveAddress(string id, string label, string address, string phone, string isDefault)
        {
            var addresses = GetAddresses();
            if (string.IsNullOrEmpty(id) || id == "0")
            {
                // Add new
                var newId = (addresses.Count > 0 ? addresses.Max(a => int.Parse(a["id"])) + 1 : 1).ToString();
                if (isDefault == "true") addresses.ForEach(a => a["isDefault"] = "false");
                addresses.Add(new Dictionary<string, string> { ["id"] = newId, ["label"] = label ?? "Home", ["address"] = address ?? "", ["phone"] = phone ?? "", ["isDefault"] = isDefault ?? "false" });
                TempData["AddressMsg"] = "Address added successfully!";
            }
            else
            {
                // Update existing
                var addr = addresses.FirstOrDefault(a => a["id"] == id);
                if (addr != null)
                {
                    if (isDefault == "true") addresses.ForEach(a => a["isDefault"] = "false");
                    addr["label"] = label ?? addr["label"];
                    addr["address"] = address ?? addr["address"];
                    addr["phone"] = phone ?? addr["phone"];
                    addr["isDefault"] = isDefault ?? addr["isDefault"];
                    TempData["AddressMsg"] = "Address updated successfully!";
                }
            }
            SaveAddresses(addresses);
            return RedirectToAction("Addresses");
        }

        [HttpPost]
        public IActionResult DeleteAddress(string id)
        {
            var addresses = GetAddresses();
            addresses.RemoveAll(a => a["id"] == id);
            SaveAddresses(addresses);
            TempData["AddressMsg"] = "Address deleted.";
            return RedirectToAction("Addresses");
        }

        [HttpGet]
        public IActionResult Support() { ViewData["Title"] = "Support Tickets"; ViewData["ActiveMenu"] = "support"; return View(); }

        [HttpGet]
        public IActionResult TicketChat(string id) { ViewData["Title"] = "Ticket Conversation"; ViewData["ActiveMenu"] = "support"; ViewBag.TicketId = id ?? "TKT-001"; return View(); }

        [HttpGet]
        public IActionResult SubmitTicket() { ViewData["Title"] = "Submit Ticket"; ViewData["ActiveMenu"] = "support"; return View(); }

        [HttpGet]
        public IActionResult PurchaseReports() { ViewData["Title"] = "Purchase Reports"; ViewData["ActiveMenu"] = "reports"; return View(); }

        [HttpGet]
        public IActionResult ChangePassword() { ViewData["Title"] = "Change Password"; ViewData["ActiveMenu"] = "password"; return View(); }

        [HttpGet]
        public IActionResult BookDetails(string id) { ViewData["Title"] = "Book Details"; ViewBag.BookId = id ?? "BK-001"; return View(); }

        [HttpGet]
        public IActionResult Checkout()
        {
            ViewData["Title"] = "Checkout";
            ViewData["IsLoggedIn"] = HttpContext.Session.GetString("IsLoggedIn") == "true";
            return View();
        }

        [HttpGet]
        public IActionResult OrderConfirmation()
        {
            if (HttpContext.Session.GetString("IsLoggedIn") != "true")
            {
                return RedirectToAction("Login", "Account", new { returnUrl = "/Customer/Checkout" });
            }
            ViewData["Title"] = "Order Confirmed";
            return View();
        }

        [HttpGet]
        public IActionResult Search(string q, string category) { ViewData["Title"] = "Search Results"; ViewBag.Query = q ?? ""; ViewBag.Category = category ?? ""; return View(); }
    }
}
