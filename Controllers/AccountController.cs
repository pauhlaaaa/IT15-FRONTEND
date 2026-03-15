using System.Security.Claims;
using System.Security.Cryptography;
using BookEase.Data;
using BookEase.Models;
using BookEase.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookEase.Controllers
{
    public class AccountController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly AuditLogService _audit;
        private readonly IEmailService _emailService;

        public AccountController(ApplicationDbContext context, AuditLogService audit, IEmailService emailService)
        {
            _context = context;
            _audit = audit;
            _emailService = emailService;
        }

        [HttpGet]
        public async Task<IActionResult> Login(string? book, string? returnUrl)
        {
            // If user is already logged in, redirect appropriately
            if (User.Identity != null && User.Identity.IsAuthenticated)
            {
                var claimUserIdStr = User.FindFirst("UserId")?.Value;
                var claimEmail = User.FindFirst(ClaimTypes.Email)?.Value;
                User? signedInUser = null;

                if (int.TryParse(claimUserIdStr, out var claimUserId))
                {
                    signedInUser = await _context.Users.FindAsync(claimUserId);
                }
                if (signedInUser == null && !string.IsNullOrWhiteSpace(claimEmail))
                {
                    var normalizedClaimEmail = claimEmail.Trim().ToLower();
                    signedInUser = await _context.Users.FirstOrDefaultAsync(u => u.Email.ToLower() == normalizedClaimEmail);
                }

                // Prevent redirect loops caused by stale/invalid auth cookies.
                if (signedInUser == null || !signedInUser.IsActive || !string.Equals(signedInUser.Status, "Active", StringComparison.OrdinalIgnoreCase))
                {
                    await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                    HttpContext.Session.Clear();
                    ViewData["SelectedBook"] = book;
                    ViewData["ReturnUrl"] = returnUrl ?? "/Customer/Account";
                    return View();
                }

                var role = signedInUser.Role;

                // Check if the authenticated user still needs to change their password
                if (role == "Admin" || role == "Staff")
                {
                    if (signedInUser.IsFirstLogin)
                        return RedirectToAction("ForceChangePassword");
                }

                // If there's a valid local returnUrl, honour it instead of going to dashboard
                if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                    return Redirect(returnUrl);

                return role switch
                {
                    "SuperAdmin" => RedirectToAction("Dashboard", "SuperAdmin"),
                    "Admin" => RedirectToAction("Dashboard", "Admin"),
                    "Staff" => RedirectToAction("Dashboard", "Staff"),
                    _ => RedirectToAction("Account", "Customer")
                };
            }

            ViewData["SelectedBook"] = book;
            ViewData["ReturnUrl"] = returnUrl ?? "/Customer/Account";
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> Login(string email, string password, string returnUrl = "")
        {
            if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(password))
            {
                ModelState.AddModelError("", "Email and password are required");
                ViewData["ReturnUrl"] = returnUrl;
                return View();
            }

            var user = await _context.Users
                .FirstOrDefaultAsync(u => u.Email.ToLower() == email.Trim().ToLower());

            if (user == null || !BCrypt.Net.BCrypt.Verify(password, user.PasswordHash))
            {
                await _audit.LogAsync("Login Failed", "Security", $"Failed login attempt for {email.Trim().ToLower()}: invalid credentials.");
                ModelState.AddModelError("", "Invalid email or password. Please try again.");
                ViewData["ReturnUrl"] = returnUrl;
                return View();
            }

            if (!user.IsActive)
            {
                await _audit.LogAsync("Login Failed", "Security", $"Failed login attempt for {user.Email}: account is archived.");
                ModelState.AddModelError("", "This account has been deactivated.");
                ViewData["ReturnUrl"] = returnUrl;
                return View();
            }

            if (user.Status != "Active")
            {
                await _audit.LogAsync("Login Failed", "Security", $"Failed login attempt for {user.Email}: account status is {user.Status}.");
                ModelState.AddModelError("", "Your account has been deactivated. Please contact an administrator.");
                ViewData["ReturnUrl"] = returnUrl;
                return View();
            }

            // Create claims-based identity for [Authorize] attribute support
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.Name, user.FullName),
                new Claim(ClaimTypes.Email, user.Email),
                new Claim(ClaimTypes.Role, user.Role),
                new Claim("UserId", user.Id.ToString())
            };

            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            var principal = new ClaimsPrincipal(identity);

            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                principal,
                new AuthenticationProperties
                {
                    IsPersistent = false,
                    ExpiresUtc = DateTimeOffset.UtcNow.AddMinutes(30)
                });

            // Also set session for backward compatibility with existing views
            HttpContext.Session.SetString("IsLoggedIn", "true");
            HttpContext.Session.SetString("UserEmail", user.Email);
            HttpContext.Session.SetString("UserRole", user.Role);
            HttpContext.Session.SetString("UserFullName", user.FullName);

            // Merge guest cart into DB cart for this user
            var guestCartJson = HttpContext.Session.GetString("GuestCart");
            if (!string.IsNullOrEmpty(guestCartJson))
            {
                var guestItems = System.Text.Json.JsonSerializer.Deserialize<List<GuestCartItem>>(guestCartJson)
                                 ?? new List<GuestCartItem>();
                foreach (var g in guestItems)
                {
                    var existing = await _context.CartItems
                        .FirstOrDefaultAsync(c => c.UserId == user.Id && c.Title == g.Title);
                    if (existing != null) { existing.Quantity += g.Quantity; }
                    else
                    {
                        _context.CartItems.Add(new Models.CartItem
                        {
                            UserId = user.Id, Title = g.Title, Price = g.Price,
                            ImageUrl = g.ImageUrl, Quantity = g.Quantity, AddedAt = DateTime.UtcNow
                        });
                    }
                }
                await _context.SaveChangesAsync();
                HttpContext.Session.Remove("GuestCart");
            }

            // Log the login action
            _context.AuditLogs.Add(new AuditLog
            {
                UserId = user.Id,
                UserEmail = user.Email,
                UserRole = user.Role,
                Action = "Login",
                Module = "System",
                Details = "User logged in",
                IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1",
                Timestamp = DateTime.UtcNow
            });
            await _context.SaveChangesAsync();

            // Force password change for first-time Admin/Staff logins
            if (user.IsFirstLogin && (user.Role == "Admin" || user.Role == "Staff"))
            {
                return RedirectToAction("ForceChangePassword");
            }

            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) && user.Role == "Customer")
            {
                return Redirect(returnUrl);
            }

            return user.Role switch
            {
                "SuperAdmin" => RedirectToAction("Dashboard", "SuperAdmin"),
                "Admin" => RedirectToAction("Dashboard", "Admin"),
                "Staff" => RedirectToAction("Dashboard", "Staff"),
                _ => RedirectToAction("Account", "Customer")
            };
        }

        [HttpPost]
        public async Task<IActionResult> Register(string firstName, string lastName, string email, string password, string confirmPassword, bool acceptedTerms = false)
        {
            if (string.IsNullOrEmpty(firstName) || string.IsNullOrEmpty(lastName) ||
                string.IsNullOrEmpty(email) || string.IsNullOrEmpty(password))
            {
                ModelState.AddModelError("", "All fields are required");
                return View("Login");
            }

            if (!acceptedTerms)
            {
                ModelState.AddModelError("", "You must agree to the Terms of Service and Privacy Policy to create an account.");
                return View("Login");
            }

            if (password != confirmPassword)
            {
                ModelState.AddModelError("", "Passwords do not match");
                return View("Login");
            }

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

            var emailExists = await _context.Users
                .AnyAsync(u => u.Email.ToLower() == email.Trim().ToLower());

            if (emailExists)
            {
                ModelState.AddModelError("", "Email already registered. Please login.");
                return View("Login");
            }

            var newUser = new User
            {
                FullName = $"{firstName.Trim()} {lastName.Trim()}",
                Email = email.Trim().ToLower(),
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(password),
                Role = "Customer",
                Status = "Active",
                CreatedAt = DateTime.UtcNow,
                IsFirstLogin = false
            };

            _context.Users.Add(newUser);
            await _context.SaveChangesAsync();

            _context.AuditLogs.Add(new AuditLog
            {
                UserId = newUser.Id,
                UserEmail = newUser.Email,
                UserRole = "Customer",
                Action = "Create",
                Module = "Users",
                Details = $"New customer registered: {newUser.FullName}",
                IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1",
                Timestamp = DateTime.UtcNow
            });
            await _context.SaveChangesAsync();

            TempData["RegistrationSuccess"] = "Registration successful! Please login.";
            return RedirectToAction("Login");
        }

        [HttpGet]
        public IActionResult GoogleLogin(string? returnUrl = null)
        {
            var redirectUrl = Url.Action("GoogleCallback", "Account", new { returnUrl });
            var properties = new AuthenticationProperties { RedirectUri = redirectUrl };
            return Challenge(properties, GoogleDefaults.AuthenticationScheme);
        }

        [HttpGet]
        public async Task<IActionResult> GoogleCallback(string? returnUrl = null)
        {
            var result = await HttpContext.AuthenticateAsync(GoogleDefaults.AuthenticationScheme);

            if (!result.Succeeded || result.Principal == null)
            {
                TempData["GoogleError"] = "Google sign-in failed. Please try again.";
                return RedirectToAction("Login");
            }

            var googleEmail = result.Principal.FindFirstValue(ClaimTypes.Email);
            var googleName = result.Principal.FindFirstValue(ClaimTypes.Name);

            if (string.IsNullOrEmpty(googleEmail))
            {
                TempData["GoogleError"] = "Could not retrieve your email from Google. Please try again.";
                return RedirectToAction("Login");
            }

            // Look up existing user by email
            var user = await _context.Users
                .FirstOrDefaultAsync(u => u.Email.ToLower() == googleEmail.Trim().ToLower());

            if (user == null)
            {
                // Auto-register as Customer
                user = new User
                {
                    FullName = googleName ?? googleEmail.Split('@')[0],
                    Email = googleEmail.Trim().ToLower(),
                    PasswordHash = BCrypt.Net.BCrypt.HashPassword(Guid.NewGuid().ToString()),
                    Role = "Customer",
                    Status = "Active",
                    CreatedAt = DateTime.UtcNow,
                    IsFirstLogin = false
                };
                _context.Users.Add(user);
                await _context.SaveChangesAsync();
            }

            if (!user.IsActive)
            {
                TempData["GoogleError"] = "This account has been deactivated.";
                return RedirectToAction("Login");
            }

            if (user.Status != "Active")
            {
                TempData["GoogleError"] = "Your account has been deactivated. Please contact an administrator.";
                return RedirectToAction("Login");
            }

            // Sign in with cookie authentication
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.Name, user.FullName),
                new Claim(ClaimTypes.Email, user.Email),
                new Claim(ClaimTypes.Role, user.Role),
                new Claim("UserId", user.Id.ToString())
            };

            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            var principal = new ClaimsPrincipal(identity);

            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                principal,
                new AuthenticationProperties
                {
                    IsPersistent = false,
                    ExpiresUtc = DateTimeOffset.UtcNow.AddMinutes(30)
                });

            HttpContext.Session.SetString("IsLoggedIn", "true");
            HttpContext.Session.SetString("UserEmail", user.Email);
            HttpContext.Session.SetString("UserRole", user.Role);
            HttpContext.Session.SetString("UserFullName", user.FullName);

            // Merge guest cart into DB cart for this user.
            var guestCartJson = HttpContext.Session.GetString("GuestCart");
            if (!string.IsNullOrEmpty(guestCartJson))
            {
                var guestItems = System.Text.Json.JsonSerializer.Deserialize<List<GuestCartItem>>(guestCartJson)
                                 ?? new List<GuestCartItem>();
                foreach (var g in guestItems)
                {
                    var existing = await _context.CartItems
                        .FirstOrDefaultAsync(c => c.UserId == user.Id && c.Title == g.Title);
                    if (existing != null)
                    {
                        existing.Quantity = Math.Min(99, existing.Quantity + g.Quantity);
                    }
                    else
                    {
                        _context.CartItems.Add(new CartItem
                        {
                            UserId = user.Id,
                            BookId = g.BookId,
                            Title = g.Title,
                            Price = g.Price,
                            ImageUrl = g.ImageUrl,
                            Quantity = Math.Max(1, Math.Min(99, g.Quantity)),
                            AddedAt = DateTime.UtcNow
                        });
                    }
                }

                await _context.SaveChangesAsync();
                HttpContext.Session.Remove("GuestCart");
            }

            // Force password change for first-time Admin/Staff
            if (user.IsFirstLogin && (user.Role == "Admin" || user.Role == "Staff"))
            {
                return RedirectToAction("ForceChangePassword");
            }

            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) && user.Role == "Customer")
            {
                return Redirect(returnUrl);
            }

            return user.Role switch
            {
                "SuperAdmin" => RedirectToAction("Dashboard", "SuperAdmin"),
                "Admin" => RedirectToAction("Dashboard", "Admin"),
                "Staff" => RedirectToAction("Dashboard", "Staff"),
                _ => RedirectToAction("Account", "Customer")
            };
        }

        [HttpGet]
        public IActionResult ForgotPassword()
        {
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ForgotPassword(string email)
        {
            if (string.IsNullOrWhiteSpace(email))
            {
                ModelState.AddModelError(string.Empty, "Please enter your email.");
                return View();
            }

            var normalizedEmail = email.Trim().ToLower();
            var user = await _context.Users.FirstOrDefaultAsync(u => u.Email.ToLower() == normalizedEmail && u.IsActive);

            // Always show a generic success message to avoid account enumeration.
            TempData["ForgotPasswordMessage"] = "If your email is registered, we sent a password reset link.";

            if (user == null)
            {
                return RedirectToAction(nameof(ForgotPassword));
            }

            var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            user.PasswordResetToken = token;
            user.PasswordResetRequestedAt = DateTime.UtcNow;
            user.PasswordResetTokenExpiresAt = DateTime.UtcNow.AddMinutes(30);
            await _context.SaveChangesAsync();

            var resetUrl = Url.Action(nameof(ResetPassword), "Account", new { token }, Request.Scheme)
                           ?? $"{Request.Scheme}://{Request.Host}/Account/ResetPassword?token={Uri.EscapeDataString(token)}";

            try
            {
                await _emailService.SendPasswordResetEmailAsync(user.Email, user.FullName, resetUrl);
            }
            catch
            {
                // Keep generic success for user flow; keep debug fallback for localhost.
                if (HttpContext.Request.Host.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase))
                {
                    TempData["ForgotPasswordDebugLink"] = resetUrl;
                }
            }

            return RedirectToAction(nameof(ForgotPassword));
        }

        [HttpGet]
        public async Task<IActionResult> ResetPassword(string token)
        {
            if (string.IsNullOrWhiteSpace(token))
            {
                TempData["ResetPasswordError"] = "Invalid password reset link.";
                return RedirectToAction(nameof(Login));
            }

            var user = await _context.Users.FirstOrDefaultAsync(u =>
                u.PasswordResetToken == token &&
                u.PasswordResetTokenExpiresAt.HasValue &&
                u.PasswordResetTokenExpiresAt.Value > DateTime.UtcNow);

            if (user == null)
            {
                TempData["ResetPasswordError"] = "This password reset link is invalid or expired.";
                return RedirectToAction(nameof(Login));
            }

            ViewData["ResetToken"] = token;
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ResetPassword(string token, string newPassword, string confirmPassword)
        {
            if (string.IsNullOrWhiteSpace(token))
            {
                TempData["ResetPasswordError"] = "Invalid password reset request.";
                return RedirectToAction(nameof(Login));
            }

            var user = await _context.Users.FirstOrDefaultAsync(u =>
                u.PasswordResetToken == token &&
                u.PasswordResetTokenExpiresAt.HasValue &&
                u.PasswordResetTokenExpiresAt.Value > DateTime.UtcNow);

            if (user == null)
            {
                TempData["ResetPasswordError"] = "This password reset link is invalid or expired.";
                return RedirectToAction(nameof(Login));
            }

            if (string.IsNullOrWhiteSpace(newPassword) || string.IsNullOrWhiteSpace(confirmPassword))
            {
                ModelState.AddModelError(string.Empty, "All fields are required.");
                ViewData["ResetToken"] = token;
                return View();
            }

            newPassword = newPassword.Trim();
            confirmPassword = confirmPassword.Trim();

            if (newPassword != confirmPassword)
            {
                ModelState.AddModelError(string.Empty, "Passwords do not match.");
                ViewData["ResetToken"] = token;
                return View();
            }

            if (!IsValidPassword(newPassword, out var validationMessage))
            {
                ModelState.AddModelError(string.Empty, validationMessage);
                ViewData["ResetToken"] = token;
                return View();
            }

            user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(newPassword);
            user.PasswordResetToken = null;
            user.PasswordResetRequestedAt = null;
            user.PasswordResetTokenExpiresAt = null;

            _context.AuditLogs.Add(new AuditLog
            {
                UserId = user.Id,
                UserEmail = user.Email,
                UserRole = user.Role,
                Action = "Update",
                Module = "Users",
                Details = "Password reset via forgot password flow",
                IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1",
                Timestamp = DateTime.UtcNow
            });

            await _context.SaveChangesAsync();

            TempData["RegistrationSuccess"] = "Password reset successful. You can now sign in.";
            return RedirectToAction(nameof(Login));
        }

        [HttpGet]
        public async Task<IActionResult> Logout()
        {
            var email = User.FindFirst(ClaimTypes.Email)?.Value ?? "unknown";
            var role = User.FindFirst(ClaimTypes.Role)?.Value ?? "unknown";
            var userIdStr = User.FindFirst("UserId")?.Value;
            int? userId = int.TryParse(userIdStr, out var uid) ? uid : null;

            _context.AuditLogs.Add(new AuditLog
            {
                UserId = userId,
                UserEmail = email,
                UserRole = role,
                Action = "Logout",
                Module = "System",
                Details = "User logged out",
                IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1",
                Timestamp = DateTime.UtcNow
            });
            await _context.SaveChangesAsync();

            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            HttpContext.Session.Clear();
            return RedirectToAction("Index", "Home");
        }

        [HttpGet]
        public IActionResult ForceChangePassword()
        {
            if (User.Identity == null || !User.Identity.IsAuthenticated)
                return RedirectToAction("Login");

            var role = User.FindFirst(ClaimTypes.Role)?.Value;
            if (role != "Admin" && role != "Staff")
                return RedirectToAction("Login");

            ViewData["UserFullName"] = User.FindFirst(ClaimTypes.Name)?.Value ?? "User";
            ViewData["UserRole"] = role;
            return View();
        }

        [HttpGet]
        public IActionResult Dashboard()
        {
            return RedirectToAction("Account", "Customer");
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

        private static bool IsValidPassword(string password, out string message)
        {
            if (password.Length < 12 || password.Length > 16)
            {
                message = $"Password must be between 12 and 16 characters. Current length: {password.Length}.";
                return false;
            }
            if (!password.Any(char.IsUpper))
            {
                message = "Password must contain at least one uppercase letter.";
                return false;
            }
            if (!password.Any(char.IsLower))
            {
                message = "Password must contain at least one lowercase letter.";
                return false;
            }
            if (!password.Any(char.IsDigit))
            {
                message = "Password must contain at least one number.";
                return false;
            }
            if (!password.Any(c => !char.IsLetterOrDigit(c)))
            {
                message = "Password must contain at least one symbol.";
                return false;
            }

            message = string.Empty;
            return true;
        }

        private bool IsUserLoggedIn()
        {
            return HttpContext.Session.GetString("IsLoggedIn") == "true";
        }
    }
}
