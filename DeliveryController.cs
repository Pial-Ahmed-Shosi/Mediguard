using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MediGuard.Data;
using MediGuard.Extensions;
using MediGuard.Models;
using MediGuard.Models.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MediGuard.Controllers
{
    /// <summary>
    /// Manager dispatch board for online deliveries. The rider-facing portal
    /// lives on <see cref="DeliverymanController"/>; nothing here touches POS.
    /// </summary>
    [Authorize(Roles = "Pharmacy Manager,Manager")]
    public class DeliveryController : Controller
    {
        private static readonly string[] OpenDeliveryStatuses =
        {
            DeliveryStatuses.Pending, DeliveryStatuses.Assigned,
            DeliveryStatuses.PickedUp, DeliveryStatuses.InTransit
        };

        private readonly ApplicationDbContext _context;

        public DeliveryController(ApplicationDbContext context)
        {
            _context = context;
        }

        // GET: /Delivery/Index  (open deliveries for this branch)
        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var pharmacyId = this.ResolvePharmacyId();
            if (pharmacyId == Guid.Empty)
            {
                TempData["OrderError"] = "No pharmacy branch is linked to your account.";
                return RedirectToAction("Index", "Dashboard");
            }

            var deliveries = await _context.Deliveries
                .AsNoTracking()
                .Include(d => d.Order).ThenInclude(o => o!.Customer)
                .Include(d => d.Deliveryman)
                .Where(d => d.PharmacyId == pharmacyId && OpenDeliveryStatuses.Contains(d.Status))
                .OrderBy(d => d.AssignedAt ?? d.CreatedAt)
                .Take(100)
                .ToListAsync();

            var riderSpellings = ApplicationRoles.SpellingsOf(ApplicationRoles.Deliveryman);
            var riders = await _context.Users
                .AsNoTracking()
                .Where(u => u.PharmacyId == pharmacyId && u.IsActive && riderSpellings.Contains(u.Role))
                .OrderBy(u => u.FullName)
                .Select(u => new QueueRiderOption { Id = u.Id, FullName = u.FullName })
                .ToListAsync();

            var model = new DeliveryBoardViewModel
            {
                Riders = riders,
                Rows = deliveries.Select(d => new DeliveryBoardRow
                {
                    DeliveryId = d.Id,
                    OrderId = d.OrderId,
                    OrderNumber = d.Order?.OrderNumber ?? string.Empty,
                    CustomerName = d.Order?.Customer?.FullName ?? d.RecipientName ?? "Customer",
                    CustomerPhone = d.RecipientPhone ?? d.Order?.Customer?.PhoneNumber,
                    Address = d.DeliveryAddress ?? d.Order?.ShippingAddress ?? "Address not provided",
                    TotalAmount = d.Order?.TotalAmount ?? 0m,
                    PaymentMethod = d.Order?.PaymentMethod ?? string.Empty,
                    PaymentStatus = d.Order?.PaymentStatus ?? string.Empty,
                    Status = d.Status,
                    RiderName = d.Deliveryman?.FullName ?? string.Empty,
                    AssignedDeliverymanId = d.DeliverymanId,
                    AssignedAtUtc = d.AssignedAt ?? d.CreatedAt,
                }).ToList(),
            };

            return View(model);
        }

        // POST: /Delivery/Assign  (JSON: { orderId, deliverymanId })
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Assign([FromBody] AssignDeliveryDto dto)
        {
            var pharmacyId = this.ResolvePharmacyId();
            if (pharmacyId == Guid.Empty || dto == null || dto.OrderId == Guid.Empty
                || string.IsNullOrWhiteSpace(dto.DeliverymanId))
            {
                return BadRequest(new { success = false, message = "Invalid request." });
            }

            var order = await _context.Orders
                .Include(o => o.Customer)
                .FirstOrDefaultAsync(o => o.Id == dto.OrderId
                                       && o.PharmacyId == pharmacyId
                                       && o.OrderType != "POS"
                                       && o.OrderType != "B2B_MEDI_PLUS"
                                       && !o.IsB2BOrder);
            if (order == null)
            {
                return NotFound(new { success = false, message = "Online order not found in your branch." });
            }

            var status = OrderStatuses.Normalize(order.OrderStatus ?? order.Status);
            if (status is OrderStatuses.Completed or OrderStatuses.Cancelled)
            {
                return BadRequest(new { success = false, message = $"Order {order.OrderNumber} is already {OrderPresentation.ShortLabel(status)}." });
            }

            var riderSpellings = ApplicationRoles.SpellingsOf(ApplicationRoles.Deliveryman);
            var rider = await _context.Users.FirstOrDefaultAsync(u =>
                u.Id == dto.DeliverymanId
                && u.PharmacyId == pharmacyId
                && u.IsActive
                && riderSpellings.Contains(u.Role));
            if (rider == null)
            {
                return BadRequest(new { success = false, message = "That deliveryman does not work at your branch." });
            }

            var now = DateTime.UtcNow;
            order.AssignedDeliverymanId = rider.Id;
            order.DeliverymanId = rider.Id;
            order.UpdatedAt = now;

            // A pickup order becomes a delivery order once a rider owns it.
            if (OrderDeliveryStatuses.Normalize(order.DeliveryStatus) == OrderDeliveryStatuses.NotRequired)
            {
                order.DeliveryStatus = OrderDeliveryStatuses.Pending;
            }

            var delivery = await _context.Deliveries.FirstOrDefaultAsync(d => d.OrderId == order.Id);
            if (delivery == null)
            {
                delivery = new Delivery
                {
                    PharmacyId = pharmacyId,
                    OrderId = order.Id,
                    DeliveryType = "B2C",
                    CreatedAt = now,
                };
                _context.Deliveries.Add(delivery);
            }
            else if (delivery.Status == DeliveryStatuses.Done)
            {
                return BadRequest(new { success = false, message = $"Delivery for {order.OrderNumber} is already completed." });
            }

            delivery.DeliverymanId = rider.Id;
            delivery.Status = DeliveryStatuses.Assigned;
            delivery.AssignedAt = now;
            delivery.UpdatedAt = now;
            delivery.CancellationReason = null;
            delivery.RecipientName ??= order.Customer?.FullName;
            delivery.RecipientPhone ??= order.Customer?.PhoneNumber;
            delivery.DeliveryAddress ??= order.ShippingAddress;

            await _context.SaveChangesAsync();

            return Json(new
            {
                success = true,
                orderId = order.Id,
                riderName = rider.FullName,
                message = $"Order {order.OrderNumber} assigned to {rider.FullName}.",
            });
        }
    }

    public class DeliveryBoardViewModel
    {
        public List<DeliveryBoardRow> Rows { get; set; } = new();
        public List<QueueRiderOption> Riders { get; set; } = new();
    }

    public class DeliveryBoardRow
    {
        public Guid DeliveryId { get; set; }
        public Guid OrderId { get; set; }
        public string OrderNumber { get; set; } = string.Empty;
        public string CustomerName { get; set; } = string.Empty;
        public string? CustomerPhone { get; set; }
        public string Address { get; set; } = string.Empty;
        public decimal TotalAmount { get; set; }
        public string PaymentMethod { get; set; } = string.Empty;
        public string PaymentStatus { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string RiderName { get; set; } = string.Empty;
        public string? AssignedDeliverymanId { get; set; }
        public DateTime AssignedAtUtc { get; set; }

        public string StatusBadge => Status switch
        {
            DeliveryStatuses.Pending or DeliveryStatuses.Assigned => "text-bg-info",
            DeliveryStatuses.PickedUp or DeliveryStatuses.InTransit => "text-bg-primary",
            DeliveryStatuses.Cancelled => "text-bg-secondary",
            _ => "text-bg-success",
        };
        public bool IsPaid => string.Equals(PaymentStatus, "PAID", StringComparison.OrdinalIgnoreCase);
        public string PlacedText => OrderPresentation.TimeAgo(AssignedAtUtc);
    }
}
