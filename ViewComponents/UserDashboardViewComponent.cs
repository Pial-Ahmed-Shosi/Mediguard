using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using MediGuard.Data;
using MediGuard.Models;
using MediGuard.Models.ViewModels;
using MediGuard.Services;

namespace MediGuard.ViewComponents
{
    public class UserDashboardViewComponent : ViewComponent
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly ApplicationDbContext _context;
        private readonly IDashboardService _dashboardService;

        public UserDashboardViewComponent(
            UserManager<ApplicationUser> userManager,
            ApplicationDbContext context,
            IDashboardService dashboardService)
        {
            _userManager = userManager;
            _context = context;
            _dashboardService = dashboardService;
        }

        public async Task<IViewComponentResult> InvokeAsync()
        {
            if (UserClaimsPrincipal?.Identity == null || !UserClaimsPrincipal.Identity.IsAuthenticated)
            {
                return Content(string.Empty);
            }

            var userId = _userManager.GetUserId(UserClaimsPrincipal);
            if (string.IsNullOrEmpty(userId))
            {
                return Content(string.Empty);
            }

            var user = await _context.Users.FindAsync(userId);
            if (user == null)
            {
                return Content(string.Empty);
            }

            var roles = await _userManager.GetRolesAsync(user);
            var canonicalRole = ApplicationRoles.Normalize(user.Role)
                ?? roles.Select(ApplicationRoles.Normalize).FirstOrDefault(x => x != null)
                ?? ApplicationRoles.Customer;

            var model = await _dashboardService.GetDashboardDataAsync(userId, user.PharmacyId, canonicalRole);
            return View(model);
        }
    }
}
