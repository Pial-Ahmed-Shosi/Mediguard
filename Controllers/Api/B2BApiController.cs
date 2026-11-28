using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MediGuard.Attributes;
using MediGuard.Data;
using MediGuard.Extensions;
using MediGuard.Models;
using MediGuard.Services;

namespace MediGuard.Controllers.Api
{
    /// <summary>
    /// Medi+ B2B REST surface for partner ERP/POS integrations.
    /// Every endpoint is gated by a partner API key (X-MediGuard-API-Key) instead of
    /// the cookie session; the tenant is resolved from the key record.
    /// </summary>
    [ApiController]
    [ApiKeyAuthorize]
    [Route("api/v1/b2b")]
    [Produces("application/json")]
    public class B2BApiController : ControllerBase
    {
        private readonly ApplicationDbContext _context;
        private readonly IMediPlusB2BService _b2bService;

        public B2BApiController(ApplicationDbContext context, IMediPlusB2BService b2bService)
        {
            _context = context;
            _b2bService = b2bService;
        }

        /// <summary>Pharmacy id stamped by <see cref="Filters.ApiKeyAuthorizeFilter"/> on success.</summary>
        private Guid CallerPharmacyId => HttpContext.Items[TenantRbacMiddlewareKey] is Guid g ? g : Guid.Empty;
        private const string TenantRbacMiddlewareKey = "PharmacyId";

        // ==========================================
        // 1. Network inventory catalogue
        // ==========================================

        // GET: /api/v1/b2b/inventory
        [HttpGet("inventory")]
        public async Task<IActionResult> Inventory()
        {
            var callerId = CallerPharmacyId;
            if (callerId == Guid.Empty)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = "Caller pharmacy could not be resolved." });
            }

            var today = DateTime.UtcNow.Date;

            // FEFO order so integrators naturally pick earliest-expiry stock first.
            var batches = await _context.Batches
                .AsNoTracking()
                .Include(b => b.Medicine)
                .Include(b => b.Pharmacy)
                .Where(b => b.Pharmacy != null && b.Pharmacy.IsB2BEnabled && b.Pharmacy.B2BStatus == "ACTIVE"
                            && b.PharmacyId != callerId
                            && b.Medicine != null && b.Medicine.IsActive
                            && b.Status == "ACTIVE"
                            && b.RemainingQuantity > 0
                            && b.ExpiryDate > today)
                .OrderBy(b => b.ExpiryDate)
                .Select(b => new
                {
                    supplierPharmacyId = b.PharmacyId,
                    supplierPharmacyName = b.Pharmacy!.Name,
                    city = b.Pharmacy!.City,
                    medicineId = b.MedicineId,
                    brandName = b.Medicine!.BrandName,
                    genericName = b.Medicine!.GenericName,
                    unit = b.Medicine!.Unit,
                    batchId = b.Id,
                    batchNumber = b.BatchNumber,
                    availableQuantity = b.RemainingQuantity,
                    unitPrice = b.SellingPrice,
                    expiryDate = b.ExpiryDate,
                    daysToExpiry = (b.ExpiryDate.Date - today).Days
                })
                .ToListAsync();

            // Near-expiry window (30-90 days) is surfaced separately for discounted network sharing.
            var payload = batches.Select(b => new
            {
                b.supplierPharmacyId,
                b.supplierPharmacyName,
                b.city,
                b.medicineId,
                b.brandName,
                b.genericName,
                b.unit,
                b.batchId,
                b.batchNumber,
                b.availableQuantity,
                b.unitPrice,
                b.expiryDate,
                b.daysToExpiry,
                nearExpiry = b.daysToExpiry >= 30 && b.daysToExpiry <= 90
            });

            return Ok(new
            {
                success = true,
                count = payload.Count(),
                nearExpiryWindowDays = new { from = 30, to = 90 },
                items = payload
            });
        }

        // ==========================================
        // 2. Bulk B2B order creation
        // ==========================================

        // POST: /api/v1/b2b/orders/create
        [HttpPost("orders/create")]
        public async Task<IActionResult> CreateOrder([FromBody] B2BBulkOrderRequest request)
        {
            var callerId = CallerPharmacyId;
            if (callerId == Guid.Empty)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = "Caller pharmacy could not be resolved." });
            }

            if (request == null || request.Items == null || !request.Items.Any())
            {
                return BadRequest(new { success = false, message = "At least one order line is required." });
            }

            var lines = request.Items
                .Select(i => (i.MedicineId, i.Quantity))
                .ToList();

            var (success, message, orderId, orderNumber) = await _b2bService.CreateB2BOrderFromMedicinesAsync(
                purchaserPharmacyId: callerId, // buyer identity always comes from the API key
                supplierPharmacyId: request.SupplierPharmacyId,
                lines: lines,
                shippingAddress: string.IsNullOrWhiteSpace(request.ShippingAddress) ? "B2B network transfer" : request.ShippingAddress.Trim(),
                notes: request.Notes,
                createPaymentLedgerEntry: true);

            if (!success)
            {
                return BadRequest(new { success = false, message });
            }

            return Ok(new { success = true, message, orderId, orderNumber });
        }

        // ==========================================
        // 3. Order status tracking
        // ==========================================

        // GET: /api/v1/b2b/orders/{id}
        [HttpGet("orders/{id:guid}")]
        public async Task<IActionResult> OrderStatus(Guid id)
        {
            var callerId = CallerPharmacyId;
            if (callerId == Guid.Empty)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = "Caller pharmacy could not be resolved." });
            }

            var order = await _context.Orders
                .AsNoTracking()
                .Include(o => o.OrderItems)
                .FirstOrDefaultAsync(o => o.Id == id && o.IsB2BOrder
                    && (o.PharmacyId == callerId || o.SupplierPharmacyId == callerId));

            if (order == null)
            {
                return NotFound(new { success = false, message = "B2B order not found for this partner." });
            }

            return Ok(new
            {
                success = true,
                orderId = order.Id,
                orderNumber = order.OrderNumber,
                orderType = order.OrderType,
                purchaserPharmacyId = order.PharmacyId,
                supplierPharmacyId = order.SupplierPharmacyId,
                status = order.OrderStatus,
                paymentStatus = order.PaymentStatus,
                deliveryStatus = order.DeliveryStatus,
                totalAmount = order.TotalAmount,
                createdAt = order.CreatedAt,
                itemCount = order.OrderItems.Count
            });
        }

        // ==========================================
        // 4. Inter-pharmacy stock transfer request
        // ==========================================

        // POST: /api/v1/b2b/transfers/request
        [HttpPost("transfers/request")]
        public async Task<IActionResult> RequestTransfer([FromBody] B2BTransferRequest request)
        {
            var callerId = CallerPharmacyId;
            if (callerId == Guid.Empty)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = "Caller pharmacy could not be resolved." });
            }

            if (request == null || string.IsNullOrWhiteSpace(request.MedicineId)
                || request.Quantity <= 0 || request.SupplierPharmacyId == Guid.Empty)
            {
                return BadRequest(new { success = false, message = "medicineId, supplierPharmacyId and a positive quantity are required." });
            }

            if (!Guid.TryParse(request.MedicineId, out var medicineId))
            {
                return BadRequest(new { success = false, message = "medicineId is not a valid GUID." });
            }

            // A transfer is a single-line emergency B2B order; FEFO allocation happens in the service.
            var (success, message, orderId, orderNumber) = await _b2bService.CreateB2BOrderFromMedicinesAsync(
                purchaserPharmacyId: callerId,
                supplierPharmacyId: request.SupplierPharmacyId,
                lines: new List<(Guid MedicineId, int Quantity)> { (medicineId, request.Quantity) },
                shippingAddress: string.IsNullOrWhiteSpace(request.DeliveryNotes)
                    ? "Emergency inter-pharmacy transfer"
                    : request.DeliveryNotes.Trim(),
                notes: "EMERGENCY STOCK TRANSFER" + (string.IsNullOrWhiteSpace(request.Reason) ? string.Empty : $" - {request.Reason.Trim()}"),
                createPaymentLedgerEntry: true);

            if (!success)
            {
                return BadRequest(new { success = false, message });
            }

            return Ok(new { success = true, message, orderId, orderNumber, transferRequested = true });
        }
    }

    /// <summary>Payload of POST /api/v1/b2b/orders/create.</summary>
    public class B2BBulkOrderRequest
    {
        public Guid SupplierPharmacyId { get; set; }
        public string? ShippingAddress { get; set; }
        public string? Notes { get; set; }
        public List<B2BBulkOrderLine> Items { get; set; } = new();
    }

    public class B2BBulkOrderLine
    {
        public Guid MedicineId { get; set; }
        public int Quantity { get; set; }
    }

    /// <summary>Payload of POST /api/v1/b2b/transfers/request.</summary>
    public class B2BTransferRequest
    {
        public Guid SupplierPharmacyId { get; set; }
        public string? MedicineId { get; set; }
        public int Quantity { get; set; }
        public string? Reason { get; set; }
        public string? DeliveryNotes { get; set; }
    }
}
