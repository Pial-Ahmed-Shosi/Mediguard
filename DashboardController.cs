using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MediGuard.Models;
using MediGuard.Services;

namespace MediGuard.Controllers
{
    [Authorize]
    public class DashboardController : Controller
    {
        private readonly IDashboardService _dashboardService;
        private readonly IDeliveryService _deliveryService;
        private readonly UserManager<ApplicationUser> _userManager;

        public DashboardController(
            IDashboardService dashboardService,
            IDeliveryService deliveryService,
            UserManager<ApplicationUser> userManager)
        {
            _dashboardService = dashboardService;
            _deliveryService = deliveryService;
            _userManager = userManager;
        }

        // GET: /Dashboard
        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? _userManager.GetUserId(User);
            if (string.IsNullOrEmpty(userId))
            {
                return RedirectToAction("Login", "Account");
            }

            var user = await _userManager.FindByIdAsync(userId);
            if (user == null)
            {
                return RedirectToAction("Logout", "Account");
            }

            var identityRoles = await _userManager.GetRolesAsync(user);
            var role = ApplicationRoles.Normalize(user.Role)
                ?? identityRoles.Select(ApplicationRoles.Normalize).FirstOrDefault(x => x != null)
                ?? ApplicationRoles.Customer;

            var summaryModel = await _dashboardService.GetDashboardDataAsync(userId, user.PharmacyId, role);

            // Riders get the dispatch board rather than the generic quick-action grid.
            if (ApplicationRoles.Is(role, ApplicationRoles.Deliveryman))
            {
                summaryModel.Rider = await _deliveryService.GetRiderDashboardAsync(userId);
            }

            return View(summaryModel);
        }
    }
}
