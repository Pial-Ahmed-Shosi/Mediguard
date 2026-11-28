using System;
using System.Security.Claims;
using System.Threading.Tasks;
using MediGuard.Models.ViewModels;
using MediGuard.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediGuard.Controllers
{
    [Authorize]
    public class CartController : Controller
    {
        private readonly ICartService _cart;

        public CartController(ICartService cart)
        {
            _cart = cart;
        }

        private string? CurrentUserId => User.FindFirstValue(ClaimTypes.NameIdentifier);

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var userId = CurrentUserId;
            if (string.IsNullOrEmpty(userId))
            {
                return Challenge();
            }

            return View(await _cart.GetCartAsync(userId));
        }

        [HttpGet]
        public async Task<IActionResult> Count()
        {
            var userId = CurrentUserId;
            if (string.IsNullOrEmpty(userId))
            {
                return Json(new { itemCount = 0 });
            }

            return Json(new { itemCount = await _cart.GetItemCountAsync(userId) });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Add([FromBody] AddToCartRequest request)
        {
            var userId = CurrentUserId;
            if (string.IsNullOrEmpty(userId))
            {
                return Unauthorized(new { success = false, message = "Please sign in to use the cart." });
            }

            if (request == null || request.ProductId == Guid.Empty)
            {
                return BadRequest(new { success = false, message = "A valid product is required." });
            }

            var result = await _cart.AddAsync(userId, request.ProductId, request.Quantity);
            return Json(result);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SetQuantity([FromBody] CartQuantityRequest request)
        {
            var userId = CurrentUserId;
            if (string.IsNullOrEmpty(userId))
            {
                return Unauthorized(new { success = false, message = "Please sign in to use the cart." });
            }

            if (request == null || request.LineId == Guid.Empty)
            {
                return BadRequest(new { success = false, message = "A valid cart line is required." });
            }

            var result = await _cart.SetQuantityAsync(userId, request.LineId, request.Quantity);
            return Json(result);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Remove([FromBody] CartLineRequest request)
        {
            var userId = CurrentUserId;
            if (string.IsNullOrEmpty(userId))
            {
                return Unauthorized(new { success = false, message = "Please sign in to use the cart." });
            }

            if (request == null || request.LineId == Guid.Empty)
            {
                return BadRequest(new { success = false, message = "A valid cart line is required." });
            }

            var result = await _cart.RemoveAsync(userId, request.LineId);
            return Json(result);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Clear()
        {
            var userId = CurrentUserId;
            if (string.IsNullOrEmpty(userId))
            {
                return Unauthorized(new { success = false, message = "Please sign in to use the cart." });
            }

            return Json(await _cart.ClearAsync(userId));
        }
    }

    public class AddToCartRequest
    {
        public Guid ProductId { get; set; }
        public int Quantity { get; set; } = 1;
    }

    public class CartQuantityRequest
    {
        public Guid LineId { get; set; }
        public int Quantity { get; set; }
    }

    public class CartLineRequest
    {
        public Guid LineId { get; set; }
    }
}
