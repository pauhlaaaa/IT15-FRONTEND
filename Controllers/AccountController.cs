using Microsoft.AspNetCore.Mvc;

namespace BookEase.Controllers
{
    public class AccountController : Controller
    {
        // Simple user store for demo (in real app, use database)
        private static readonly Dictionary<string, (string Password, string Role)> Users = new();

        [HttpGet]
        public IActionResult Login(string? book, string? returnUrl)
        {
            ViewData["SelectedBook"] = book;
            ViewData["ReturnUrl"] = returnUrl ?? "/Account/Dashboard";
            return View();
        }

        [HttpPost]
        public IActionResult Login(string email, string password, string returnUrl = null)
        {
            if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(password))
            {
                ModelState.AddModelError("", "Email and password are required");
                ViewData["ReturnUrl"] = returnUrl;
                return View();
            }

            if (Users.TryGetValue(email, out var user) && user.Password == password)
            {
                HttpContext.Session.SetString("IsLoggedIn", "true");
                HttpContext.Session.SetString("UserEmail", email);
                HttpContext.Session.SetString("UserRole", user.Role);

                // If there is a returnUrl and the user is a Customer, go back to where they came from
                if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) && user.Role == "Customer")
                {
                    return Redirect(returnUrl);
                }

                // Redirect to the dashboard based on role
                return user.Role switch
                {
                    "SuperAdmin" => RedirectToAction("Dashboard", "SuperAdmin"),
                    "Admin" => RedirectToAction("Dashboard", "Admin"),
                    "Staff" => RedirectToAction("Dashboard", "Staff"),
                    _ => RedirectToAction("Account", "Customer") // Customer homepage
                };
            }

            ModelState.AddModelError("", "Invalid email or password. Please register first.");
            ViewData["ReturnUrl"] = returnUrl;
            return View();
        }

        [HttpPost]
        public IActionResult Register(string firstName, string lastName, string email, string password, string confirmPassword, string role = "Customer")
        {
            if (string.IsNullOrEmpty(firstName) || string.IsNullOrEmpty(lastName) ||
                string.IsNullOrEmpty(email) || string.IsNullOrEmpty(password))
            {
                ModelState.AddModelError("", "All fields are required");
                return View("Login");
            }

            if (password != confirmPassword)
            {
                ModelState.AddModelError("", "Passwords do not match");
                return View("Login");
            }

            // Password strength validation: 12-16 chars, upper, lower, number, symbol
            if (password.Length < 12 || password.Length > 16)
            {
                ModelState.AddModelError("", "Password must be between 12 and 16 characters.");
                return View("Login");
            }
            if (!password.Any(char.IsUpper))
            {
                ModelState.AddModelError("", "Password must contain at least one uppercase letter.");
                return View("Login");
            }
            if (!password.Any(char.IsLower))
            {
                ModelState.AddModelError("", "Password must contain at least one lowercase letter.");
                return View("Login");
            }
            if (!password.Any(char.IsDigit))
            {
                ModelState.AddModelError("", "Password must contain at least one number.");
                return View("Login");
            }
            if (!password.Any(c => !char.IsLetterOrDigit(c)))
            {
                ModelState.AddModelError("", "Password must contain at least one symbol.");
                return View("Login");
            }

            if (Users.ContainsKey(email))
            {
                ModelState.AddModelError("", "Email already registered. Please login.");
                return View("Login");
            }

            // Validate the role value
            var validRoles = new[] { "Customer", "Staff", "Admin", "SuperAdmin" };
            if (!validRoles.Contains(role))
            {
                role = "Customer";
            }

            Users[email] = (password, role);

            TempData["RegistrationSuccess"] = role switch
            {
                "SuperAdmin" => "Super Admin account created! Please login to access the Super Admin Dashboard.",
                "Admin" => "Admin account created! Please login to access the Admin Dashboard.",
                "Staff" => "Staff account created! Please login to access the Staff Dashboard.",
                _ => "Registration successful! Please login."
            };
            return RedirectToAction("Login");
        }

        [HttpGet]
        public IActionResult Logout()
        {
            HttpContext.Session.Clear();
            return RedirectToAction("Index", "Home");
        }

        [HttpGet]
        public IActionResult Dashboard()
        {
            if (!IsUserLoggedIn())
            {
                return RedirectToAction("Login");
            }
            return View();
        }

        [HttpGet]
        public IActionResult Orders()
        {
            if (!IsUserLoggedIn()) return RedirectToAction("Login");
            return View();
        }

        [HttpGet]
        public IActionResult Invoices()
        {
            if (!IsUserLoggedIn()) return RedirectToAction("Login");
            return View();
        }

        [HttpGet]
        public IActionResult Support()
        {
            if (!IsUserLoggedIn()) return RedirectToAction("Login");
            return View();
        }

        [HttpPost]
        public IActionResult SubmitTicket(string subject, string message, string? relatedOrder, string priority)
        {
            if (!IsUserLoggedIn()) return RedirectToAction("Login");
            TempData["TicketSuccess"] = "Support ticket submitted successfully! We'll get back to you within 24 hours.";
            return RedirectToAction("Support");
        }

        [HttpGet]
        public IActionResult Profile()
        {
            if (!IsUserLoggedIn()) return RedirectToAction("Login");
            return View();
        }

        [HttpPost]
        public IActionResult UpdateProfile(string firstName, string lastName, string email)
        {
            if (!IsUserLoggedIn()) return RedirectToAction("Login");
            TempData["ProfileSuccess"] = "Profile updated successfully!";
            return RedirectToAction("Profile");
        }

        [HttpPost]
        public IActionResult ChangePassword(string currentPassword, string newPassword, string confirmNewPassword)
        {
            if (!IsUserLoggedIn()) return RedirectToAction("Login");
            if (newPassword != confirmNewPassword)
            {
                TempData["PasswordError"] = "New passwords do not match.";
                return RedirectToAction("Profile");
            }
            TempData["ProfileSuccess"] = "Password changed successfully!";
            return RedirectToAction("Profile");
        }

        private bool IsUserLoggedIn()
        {
            return HttpContext.Session.GetString("IsLoggedIn") == "true";
        }
    }
}
