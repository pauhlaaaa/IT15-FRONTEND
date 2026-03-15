using System.Security.Cryptography;
using BookEase.Data;
using BookEase.Models;
using BookEase.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookEase.Controllers
{
    [Route("api/users")]
    [ApiController]
    public class UserController : ControllerBase
    {
        private readonly ApplicationDbContext _context;
        private readonly IEmailService _emailService;
        private readonly ILogger<UserController> _logger;

        public UserController(
            ApplicationDbContext context,
            IEmailService emailService,
            ILogger<UserController> logger)
        {
            _context = context;
            _emailService = emailService;
            _logger = logger;
        }

        [HttpPost("toggle-status")]
        [Authorize(Roles = "SuperAdmin,Admin")]
        public async Task<IActionResult> ToggleStatus([FromBody] ToggleStatusRequest req)
        {
            var user = await _context.Users.FindAsync(req.UserId);
            if (user == null) return NotFound(new { success = false, message = "User not found." });
            user.Status = req.Status;
            await _context.SaveChangesAsync();
            return Ok(new { success = true, message = $"User status updated to {req.Status}." });
        }

        [HttpGet]
        [Authorize(Roles = "SuperAdmin,Admin")]
        public async Task<IActionResult> GetUsers([FromQuery] string? role)
        {
            var query = _context.Users.Where(u => u.IsActive).AsQueryable();

            if (!string.IsNullOrEmpty(role))
            {
                query = query.Where(u => u.Role == role);
            }
            else
            {
                query = query.Where(u => u.Role == "Admin" || u.Role == "Staff");
            }

            var users = await query
                .OrderByDescending(u => u.CreatedAt)
                .Select(u => new
                {
                    u.Id,
                    u.FullName,
                    u.Email,
                    u.Role,
                    u.Status,
                    u.CreatedAt
                })
                .ToListAsync();

            return Ok(users);
        }

        [HttpPost("create-staff")]
        [Authorize(Roles = "SuperAdmin,Admin")]
        public async Task<IActionResult> CreateStaffAccount([FromBody] CreateUserRequest request)
        {
            var requestedRole = (request.Role ?? string.Empty).Trim();

            // SuperAdmin can only create Admin accounts from SuperAdmin area.
            if (User.IsInRole("SuperAdmin") && !string.Equals(requestedRole, "Admin", StringComparison.OrdinalIgnoreCase))
            {
                return Forbid();
            }

            // Only SuperAdmin can create Admin accounts.
            if (!User.IsInRole("SuperAdmin") && string.Equals(requestedRole, "Admin", StringComparison.OrdinalIgnoreCase))
            {
                return Forbid();
            }

            if (!ModelState.IsValid)
            {
                var errors = ModelState.Values
                    .SelectMany(v => v.Errors)
                    .Select(e => e.ErrorMessage)
                    .ToList();
                return BadRequest(new { message = string.Join(" ", errors) });
            }

            // Check for duplicate email
            var emailExists = await _context.Users
                .AnyAsync(u => u.Email.ToLower() == request.Email.ToLower());

            if (emailExists)
            {
                return Conflict(new { message = "A user with this email address already exists." });
            }

            // Step 1: Generate a secure random 10-character password
            var plainPassword = GenerateSecurePassword(10);
            var email = request.Email.Trim().ToLower();
            var fullName = request.FullName.Trim();

            // Step 2: Build the login page URL
            var loginUrl = $"{Request.Scheme}://{Request.Host}/Account/Login";

            // Step 3: Try to send the email FIRST (before saving to DB)
            bool emailSent = false;
            string emailError = "";
            try
            {
                await _emailService.SendStaffWelcomeEmailAsync(email, fullName, plainPassword, loginUrl);
                emailSent = true;
                _logger.LogInformation("Welcome email sent to {Email} successfully.", email);
            }
            catch (Exception ex)
            {
                emailError = ex.Message;
                _logger.LogError(ex, "Email delivery failed for {Email}. Account will NOT be saved.", email);
            }

            // Step 4: Only save the user to the DB if the email was sent successfully
            if (!emailSent)
            {
                return BadRequest(new
                {
                    message = "Email failed to send. Account was not created. Check SMTP settings.",
                    smtpError = emailError,
                    emailSent = false,
                    generatedEmail = email,
                    generatedPassword = plainPassword
                });
            }

            // Email was sent — now hash password and save user
            var passwordHash = BCrypt.Net.BCrypt.HashPassword(plainPassword);

            var newUser = new User
            {
                FullName = fullName,
                Email = email,
                PasswordHash = passwordHash,
                Role = requestedRole,
                Status = "Active",
                CreatedAt = DateTime.UtcNow,
                IsFirstLogin = true
            };

            try
            {
                _context.Users.Add(newUser);
                await _context.SaveChangesAsync();
                _logger.LogInformation("Account created for {Email} with role {Role}.", newUser.Email, newUser.Role);
            }
            catch (DbUpdateException ex)
            {
                _logger.LogError(ex, "Database error while creating account for {Email}.", email);
                return StatusCode(500, new { message = "Email was sent but failed to save the user account. Please try again." });
            }

            return Ok(new
            {
                message = "Account created and credentials sent to Gmail successfully!",
                emailSent = true,
                userId = newUser.Id,
                generatedEmail = newUser.Email,
                generatedPassword = plainPassword
            });
        }

        [HttpPost("update-first-password")]
        [Authorize(Roles = "Admin,Staff")]
        public async Task<IActionResult> UpdateFirstPassword([FromBody] UpdatePasswordRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.NewPassword) || string.IsNullOrWhiteSpace(request.ConfirmPassword))
            {
                return BadRequest(new { message = "Both password fields are required." });
            }

            if (request.NewPassword != request.ConfirmPassword)
            {
                return BadRequest(new { message = "Passwords do not match." });
            }

            if (request.NewPassword.Length < 8)
            {
                return BadRequest(new { message = "Password must be at least 8 characters." });
            }

            var userIdClaim = User.FindFirst("UserId")?.Value;
            if (string.IsNullOrEmpty(userIdClaim) || !int.TryParse(userIdClaim, out var userId))
            {
                return Unauthorized(new { message = "User not authenticated." });
            }

            var user = await _context.Users.FindAsync(userId);
            if (user == null)
            {
                return NotFound(new { message = "User not found." });
            }

            user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.NewPassword);
            user.IsFirstLogin = false;

            try
            {
                await _context.SaveChangesAsync();
                _logger.LogInformation("First-login password updated for {Email}.", user.Email);
            }
            catch (DbUpdateException ex)
            {
                _logger.LogError(ex, "Failed to update password for {Email}.", user.Email);
                return StatusCode(500, new { message = "Failed to update password. Please try again." });
            }

            return Ok(new
            {
                message = "Password updated! Welcome to BookEase.",
                role = user.Role
            });
        }

        /// <summary>
        /// Generates a cryptographically secure random password of the specified length.
        /// Guarantees at least one uppercase, one lowercase, one digit, and one symbol.
        /// </summary>
        private static string GenerateSecurePassword(int length)
        {
            const string uppercase = "ABCDEFGHJKLMNPQRSTUVWXYZ";
            const string lowercase = "abcdefghjkmnpqrstuvwxyz";
            const string digits = "23456789";
            const string symbols = "!@#$%&*?";
            const string allChars = uppercase + lowercase + digits + symbols;

            var password = new char[length];

            password[0] = uppercase[RandomNumberGenerator.GetInt32(uppercase.Length)];
            password[1] = lowercase[RandomNumberGenerator.GetInt32(lowercase.Length)];
            password[2] = digits[RandomNumberGenerator.GetInt32(digits.Length)];
            password[3] = symbols[RandomNumberGenerator.GetInt32(symbols.Length)];

            for (int i = 4; i < length; i++)
            {
                password[i] = allChars[RandomNumberGenerator.GetInt32(allChars.Length)];
            }

            // Fisher-Yates shuffle
            for (int i = password.Length - 1; i > 0; i--)
            {
                int j = RandomNumberGenerator.GetInt32(i + 1);
                (password[i], password[j]) = (password[j], password[i]);
            }

            return new string(password);
        }
    }
}
