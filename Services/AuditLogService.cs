using BookEase.Data;
using BookEase.Models;
using Microsoft.EntityFrameworkCore;

namespace BookEase.Services
{
    public class AuditLogService
    {
        private readonly ApplicationDbContext _context;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public AuditLogService(ApplicationDbContext context, IHttpContextAccessor httpContextAccessor)
        {
            _context = context;
            _httpContextAccessor = httpContextAccessor;
        }

        public async Task LogAsync(string action, string module, string details = "")
        {
            try
            {
                var httpContext = _httpContextAccessor.HttpContext;
                var userEmail = httpContext?.User?.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value
                             ?? httpContext?.User?.FindFirst("Email")?.Value
                             ?? "system";
                var userRole = httpContext?.User?.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value
                            ?? httpContext?.User?.FindFirst("Role")?.Value
                            ?? "System";
                var userIdStr = httpContext?.User?.FindFirst("UserId")?.Value;
                int? userId = int.TryParse(userIdStr, out var uid) ? uid : null;

                if (userId.HasValue)
                {
                    var exists = await _context.Users.AsNoTracking().AnyAsync(u => u.Id == userId.Value);
                    if (!exists) userId = null;
                }

                var ip = httpContext?.Connection?.RemoteIpAddress?.ToString() ?? "127.0.0.1";

                var log = new AuditLog
                {
                    UserId = userId,
                    UserEmail = Limit(userEmail, 150),
                    UserRole = Limit(userRole, 30),
                    Action = Limit(action, 50),
                    Module = Limit(module, 50),
                    Details = Limit(details, 500),
                    IpAddress = Limit(ip, 50),
                    Timestamp = DateTime.UtcNow
                };

                _context.AuditLogs.Add(log);
                await _context.SaveChangesAsync();
            }
            catch
            {
                // Audit logging should never break primary business actions.
            }
        }

        private static string Limit(string value, int maxLength)
        {
            if (string.IsNullOrEmpty(value))
                return string.Empty;
            return value.Length <= maxLength ? value : value[..maxLength];
        }
    }
}
