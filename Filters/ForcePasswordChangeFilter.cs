using System.Security.Claims;
using BookEase.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace BookEase.Filters
{
    public class ForcePasswordChangeFilter : IAsyncActionFilter
    {
        private readonly ApplicationDbContext _context;

        public ForcePasswordChangeFilter(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            var user = context.HttpContext.User;

            if (user.Identity != null && user.Identity.IsAuthenticated)
            {
                var role = user.FindFirst(ClaimTypes.Role)?.Value;

                if (role == "Admin" || role == "Staff")
                {
                    var controller = (context.RouteData.Values["controller"]?.ToString() ?? "").ToLower();
                    var action = (context.RouteData.Values["action"]?.ToString() ?? "").ToLower();

                    // Allow the ForceChangePassword page itself and the API endpoint
                    bool isAllowed = (controller == "account" && action == "forcechangepassword") ||
                                     (controller == "account" && action == "logout") ||
                                     context.HttpContext.Request.Path.StartsWithSegments("/api/users/update-first-password");

                    if (!isAllowed)
                    {
                        var userIdStr = user.FindFirst("UserId")?.Value;
                        if (int.TryParse(userIdStr, out var userId))
                        {
                            var dbUser = await _context.Users.FindAsync(userId);
                            if (dbUser != null && dbUser.IsFirstLogin)
                            {
                                context.Result = new RedirectToActionResult("ForceChangePassword", "Account", null);
                                return;
                            }
                        }
                    }
                }
            }

            await next();
        }
    }
}
