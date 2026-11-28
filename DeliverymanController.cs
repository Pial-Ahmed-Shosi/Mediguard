using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MediGuard.Models.ViewModels;
using MediGuard.Services;

namespace MediGuard.Controllers
{
    [Authorize(Roles = "Deliveryman")]
    public class DeliverymanController : Controller
    {
        private readonly IDeliveryService _deliveryService;

        public DeliverymanController(IDeliveryService deliveryService)
        {
            _deliveryService = deliveryService;
        }

        // GET: /Deliveryman/Index (Main Delivery Dashboard View)
        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(currentUserId))
            {
                return RedirectToAction("Login", "Account");
            }

            var model = await _deliveryService.GetRiderDashboardAsync(currentUserId);
            return View(model);
        }

        // GET: /Deliveryman/GetMyDeliveries?statusFilter=PENDING
        [HttpGet]
        public async Task<IActionResult> GetMyDeliveries(string statusFilter = "PENDING")
        {
            var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(currentUserId))
            {
                return Unauthorized(new { message = "User identification error." });
            }

            var deliveries = await _deliveryService.GetDeliveriesForUserAsync(currentUserId, statusFilter);
            return Json(new { success = true, data = deliveries });
        }

        // POST: /Deliveryman/UpdateStatus
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateStatus([FromBody] UpdateDeliveryStatusDto dto)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(new { success = false, message = "Invalid data submitted." });
            }

            var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(currentUserId))
            {
                return Unauthorized(new { success = false, message = "User identification error." });
            }

            var (success, message) = await _deliveryService.UpdateDeliveryStatusAsync(currentUserId, dto);
            if (!success)
            {
                return BadRequest(new { success = false, message });
            }

            return Json(new { success = true, message });
        }
    }
}