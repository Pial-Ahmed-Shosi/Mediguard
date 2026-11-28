using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using MediGuard.Data;
using MediGuard.Models;
using MediGuard.Models.ViewModels;
using MediGuard.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MediGuard.Controllers
{
    [Authorize]
    public class CheckoutController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly IOrderPlacementService _orders;

        public CheckoutController(ApplicationDbContext context, IOrderPlacementService orders)
        {
            _context = context;
            _orders = orders;
        }

        private string? CurrentUserId => User.FindFirstValue(ClaimTypes.NameIdentifier);

        // POST: /Checkout/PlaceOrder - turns the live cart into a reserved order
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> PlaceOrder()
        {
            var userId = CurrentUserId;
            if (string.IsNullOrWhiteSpace(userId))
            {
                return Challenge();
            }

            var result = await _orders.PlaceOrderFromCartAsync(userId);

            if (!result.Success)
            {
                TempData["CartError"] = result.Message;
                return RedirectToAction("Index", "Cart");
            }

            return RedirectToAction(nameof(Payment), new { orderId = result.OrderId });
        }

        // GET: /Checkout/Payment?orderId=...
        [HttpGet]
        public async Task<IActionResult> Payment(Guid orderId, string? error = null)
        {
            var userId = CurrentUserId;
            if (string.IsNullOrWhiteSpace(userId))
            {
                return Challenge();
            }

            var paidAlready = await _context.Orders.AnyAsync(o =>
                o.Id == orderId
                && (o.CustomerId == userId || o.UserId == userId)
                && o.PaymentStatus == "PAID");

            if (paidAlready)
            {
                return RedirectToAction(nameof(Confirmation), new { orderId });
            }

            var model = await BuildPaymentModelAsync(orderId);
            if (model == null)
            {
                return NotFound();
            }

            if (!string.IsNullOrWhiteSpace(error))
            {
                model.ErrorMessage = error;
            }

            if (model.ErrorMessage == null && TempData["CheckoutNotice"] is string notice)
            {
                model.ErrorMessage = notice;
            }

            return View(model);
        }

        // POST: /Checkout/Complete
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Complete(CheckoutFormModel form)
        {
            var userId = CurrentUserId;
            if (string.IsNullOrWhiteSpace(userId))
            {
                return Challenge();
            }

            if (form.OrderId == Guid.Empty)
            {
                return RedirectToAction("Index", "Cart");
            }

            var result = await _orders.CompleteCheckoutAsync(userId, new CheckoutRequest
            {
                OrderId = form.OrderId,
                Method = form.Method,
                Fulfillment = form.Fulfillment,
                DeliveryAddress = form.Address,
                Phone = form.Phone,
                Instructions = form.Instructions,
                SavedMethodId = form.SavedMethodId,
                WalletAccount = form.WalletAccount,
                CardNumber = form.CardNumber,
                SaveMethod = form.SaveMethod,
                MethodLabel = form.MethodLabel
            });

            if (!result.Success)
            {
                return RedirectToAction(nameof(Payment), new { orderId = form.OrderId, error = result.Message });
            }

            return RedirectToAction(nameof(Confirmation), new
            {
                orderId = result.OrderId,
                status = result.PaymentStatus,
                txId = result.TransactionId,
                paymentMethod = form.Method
            });
        }

        // POST: /Checkout/ForgetMethod - remove a stored instrument
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ForgetMethod(Guid id, Guid orderId)
        {
            var userId = CurrentUserId;
            if (string.IsNullOrWhiteSpace(userId))
            {
                return Challenge();
            }

            var method = await _context.SavedPaymentMethods
                .FirstOrDefaultAsync(s => s.Id == id && s.UserId == userId);

            if (method != null)
            {
                _context.SavedPaymentMethods.Remove(method);
                await _context.SaveChangesAsync();
            }

            return RedirectToAction(nameof(Payment), new { orderId });
        }

        // GET: /Checkout/Confirmation?orderId=...
        [HttpGet]
        public async Task<IActionResult> Confirmation(
            [FromQuery] Guid orderId,
            [FromQuery] string? status = null,
            [FromQuery] string? txId = null,
            [FromQuery] string? paymentMethod = null)
        {
            if (orderId == Guid.Empty)
            {
                return BadRequest("A valid order ID is required.");
            }

            var userId = CurrentUserId;
            if (string.IsNullOrWhiteSpace(userId))
            {
                return Challenge();
            }

            var order = await _context.Orders
                .AsNoTracking()
                .Include(o => o.Pharmacy)
                .Where(o => o.Id == orderId && (o.CustomerId == userId || o.UserId == userId))
                .FirstOrDefaultAsync();

            if (order == null)
            {
                return NotFound();
            }

            var customer = await _context.Users
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == userId);

            var payment = await _context.Payments
                .AsNoTracking()
                .Where(p => p.OrderId == order.Id)
                .OrderByDescending(p => p.CreatedAt)
                .FirstOrDefaultAsync();

            var itemCount = await _context.OrderItems
                .Where(i => i.OrderId == order.Id)
                .SumAsync(i => (int?)i.Quantity) ?? 0;

            var methodFromRoute = NormaliseMethodLabel(paymentMethod, payment?.PaymentMethod, order.PaymentMethod);
            var isCashOnDelivery = methodFromRoute == "Cash on Delivery";
            var requiresApproval = string.Equals(
                OrderStatuses.Normalize(order.OrderStatus ?? order.Status),
                OrderStatuses.PendingApproval,
                StringComparison.Ordinal);

            var effectiveStatus = !string.IsNullOrWhiteSpace(status)
                ? status.Trim().ToUpperInvariant()
                : payment?.Status?.Trim().ToUpperInvariant() ?? order.PaymentStatus;

            var isSuccessful = !isCashOnDelivery &&
                (effectiveStatus is "SUCCEEDED" or "SUCCESS" or "PAID" or "COMPLETED");

            var isFailed = effectiveStatus is "FAILED" or "CANCELED" or "CANCELLED" or "DECLINED";

            var effectiveTxId = !string.IsNullOrWhiteSpace(txId)
                ? txId
                : (!string.IsNullOrWhiteSpace(payment?.GatewayTransactionId) ? payment.GatewayTransactionId : "N/A");

            var displayName = !string.IsNullOrWhiteSpace(customer?.FullName)
                ? customer.FullName
                : (User.Identity?.Name ?? "Valued Customer");

            var nameParts = displayName.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var computedInitials = string.Concat(nameParts.Select(part => char.ToUpperInvariant(part[0])));
            if (string.IsNullOrWhiteSpace(computedInitials))
            {
                computedInitials = "CU";
            }

            var message = isCashOnDelivery
                ? "Order placed. Pay ৳" + order.TotalAmount.ToString("N2") + " in cash when the rider hands over your medicines."
                : isSuccessful
                    ? (requiresApproval
                        ? "Payment received. A pharmacist will verify the prescription, then the pharmacy starts preparing your order."
                        : "Payment received. The pharmacy has your order and is preparing it now.")
                    : isFailed
                        ? "Your transaction could not be completed. Please check your details or choose another payment method."
                        : "Your payment is awaiting confirmation from the payment gateway.";

            var model = new OrderConfirmationViewModel
            {
                OrderId = order.Id,
                CustomerName = displayName,
                CustomerInitials = computedInitials,
                OrderNumber = order.OrderNumber,
                PaymentStatus = effectiveStatus,
                IsPaymentSuccessful = isSuccessful,
                IsPaymentFailed = isFailed,
                IsCashOnDelivery = isCashOnDelivery,
                RequiresPharmacyApproval = requiresApproval,
                TransactionReferenceId = effectiveTxId,
                TotalPaidAmount = isSuccessful && payment != null ? payment.Amount : order.TotalAmount,
                OrderTotalAmount = order.TotalAmount,
                PaymentMethod = methodFromRoute,
                PharmacyName = order.Pharmacy?.Name ?? "MediGuard pharmacy",
                DeliveryAddress = order.ShippingAddress,
                ItemCount = itemCount,
                EstimatedDeliveryTimeframe = "Within 1-2 hours",
                PaymentStatusMessage = message
            };

            return View(model);
        }

        private async Task<PaymentCheckoutViewModel?> BuildPaymentModelAsync(Guid orderId)
        {
            var userId = CurrentUserId;
            if (string.IsNullOrWhiteSpace(userId) || orderId == Guid.Empty)
            {
                return null;
            }

            var order = await _context.Orders
                .AsNoTracking()
                .Include(o => o.Pharmacy)
                .Include(o => o.OrderItems)
                    .ThenInclude(i => i.Medicine)
                .ThenInclude(m => m!.Manufacturer)
                .FirstOrDefaultAsync(o => o.Id == orderId && (o.CustomerId == userId || o.UserId == userId));

            if (order == null)
            {
                return null;
            }

            var customer = await _context.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);

            var medicineIds = order.OrderItems.Select(i => i.MedicineId).Distinct().ToList();
            var images = await _context.StorefrontProducts
                .Where(p => p.PharmacyId == order.PharmacyId && p.MedicineId != null && medicineIds.Contains(p.MedicineId.Value))
                .Select(p => new { p.MedicineId, p.ImageUrl })
                .ToListAsync();
            var imageByMedicine = images
                .GroupBy(x => x.MedicineId!.Value)
                .ToDictionary(g => g.Key, g => g.First().ImageUrl);

            var items = order.OrderItems
                .GroupBy(i => i.MedicineId)
                .Select(group =>
                {
                    var first = group.First();
                    var quantity = group.Sum(i => i.Quantity);

                    return new PaymentCheckoutItemViewModel
                    {
                        MedicineName = first.Medicine?.BrandName ?? "Medicine",
                        DosageForm = first.Medicine?.Unit ?? string.Empty,
                        Strength = first.Medicine?.GenericName ?? string.Empty,
                        Manufacturer = first.Medicine?.Manufacturer?.Name ?? string.Empty,
                        PackagingNote = string.Empty,
                        RequiresPrescription = first.Medicine?.RequiresPrescription == true,
                        ImageUrl = imageByMedicine.TryGetValue(group.Key, out var url) ? url ?? string.Empty : string.Empty,
                        Quantity = quantity,
                        UnitPrice = first.UnitPrice,
                        LineTotal = Math.Round(group.Sum(i => i.TotalPrice), 2)
                    };
                })
                .OrderBy(i => i.MedicineName)
                .ToList();

            var savedMethods = await _context.SavedPaymentMethods
                .AsNoTracking()
                .Where(s => s.UserId == userId)
                .OrderByDescending(s => s.IsDefault)
                .ThenBy(s => s.CreatedAt)
                .Select(s => new SavedPaymentMethodOptionModel
                {
                    Id = s.Id,
                    Kind = s.Kind,
                    Provider = s.Provider,
                    Label = s.Label,
                    AccountTail = s.AccountTail,
                    IsDefault = s.IsDefault
                })
                .ToListAsync();

            return new PaymentCheckoutViewModel
            {
                OrderId = order.Id,
                OrderNumber = order.OrderNumber,
                RequiresPrescription = items.Count > 0 && order.OrderItems.Any(i => i.Medicine?.RequiresPrescription == true),
                CustomerName = customer?.FullName ?? (User.Identity?.Name ?? "Valued Customer"),
                CustomerEmail = customer?.Email ?? string.Empty,
                CustomerPhone = customer?.PhoneNumber ?? string.Empty,
                ShippingAddress = order.ShippingAddress ?? string.Empty,
                PharmacyName = order.Pharmacy?.Name ?? "MediGuard pharmacy",
                PharmacyAddress = order.Pharmacy == null
                    ? string.Empty
                    : $"{order.Pharmacy.Address}, {order.Pharmacy.City}",
                Items = items,
                SavedMethods = savedMethods,
                Subtotal = order.Subtotal,
                DeliveryFee = order.DeliveryFee,
                TotalAmount = order.TotalAmount
            };
        }

        private static string NormaliseMethodLabel(string? fromRoute, string? fromPayment, string? fromOrder)
        {
            var value = (fromRoute ?? string.Empty).Trim().ToUpperInvariant();
            return value switch
            {
                "COD" or "CASH" or "CASH_ON_DELIVERY" => "Cash on Delivery",
                "BKASH" => "bKash",
                "NAGAD" => "Nagad",
                "ROCKET" => "Rocket",
                "CARD" => "Card",
                _ => string.Equals(fromPayment, SavedPaymentMethod.KindCard, StringComparison.OrdinalIgnoreCase)
                        ? "Card"
                        : (string.Equals(fromOrder, "CASH", StringComparison.OrdinalIgnoreCase)
                            ? "Cash on Delivery"
                            : "Online payment"),
            };
        }
    }

    public class CheckoutFormModel
    {
        public Guid OrderId { get; set; }
        public string Method { get; set; } = "COD";
        public string Fulfillment { get; set; } = "delivery";
        public string? Address { get; set; }
        public string? Phone { get; set; }
        public string? Instructions { get; set; }
        public Guid? SavedMethodId { get; set; }
        public string? WalletAccount { get; set; }
        public string? CardNumber { get; set; }
        public bool SaveMethod { get; set; }
        public string? MethodLabel { get; set; }
    }
}
