using BookEase.Data;
using BookEase.Models;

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
            var httpContext = _httpContextAccessor.HttpContext;
            var userEmail = httpContext?.User?.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value
                         ?? httpContext?.User?.FindFirst("Email")?.Value
                         ?? "system";
            var userRole = httpContext?.User?.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value
                        ?? httpContext?.User?.FindFirst("Role")?.Value
                        ?? "System";
            var userIdStr = httpContext?.User?.FindFirst("UserId")?.Value;
            int? userId = int.TryParse(userIdStr, out var uid) ? uid : null;

            var ip = httpContext?.Connection?.RemoteIpAddress?.ToString() ?? "127.0.0.1";

            var log = new AuditLog
            {
                UserId = userId,
                UserEmail = userEmail,
                UserRole = userRole,
                Action = action,
                Module = module,
                Details = details,
                IpAddress = ip,
                Timestamp = DateTime.UtcNow
            };

            _context.AuditLogs.Add(log);
            await _context.SaveChangesAsync();
        }
    }
}
