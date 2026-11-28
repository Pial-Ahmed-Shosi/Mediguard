using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MediGuard.Data;
using MediGuard.Extensions;
using MediGuard.Models;
using MediGuard.Models.ViewModels;
using MediGuard.Services;

namespace MediGuard.Controllers
{
    /// <summary>
    /// Browser-facing B2B module pages (invoice printing) for pharmacy staff whose
    /// branch is a counterparty of the order. API-key governance lives on /Pharmacy/B2BSettings.
    /// </summary>
    [Authorize(Roles = "Pharmacy Manager,Admin")]
    public class B2BController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly IMediPlusB2BService _b2bService;

        public B2BController(ApplicationDbContext context, IMediPlusB2BService b2bService)
        {
            _context = context;
            _b2bService = b2bService;
        }

        // GET: /B2B/Invoice/{id}
        [HttpGet]
        public async Task<IActionResult> Invoice(Guid id)
        {
            var callerPharmacyId = this.ResolvePharmacyId();

            var order = await _context.Orders
                .AsNoTracking()
                .Include(o => o.OrderItems).ThenInclude(oi => oi.Medicine)
                .Include(o => o.OrderItems).ThenInclude(oi => oi.Batch)
                .Include(o => o.Pharmacy)
                .Include(o => o.SupplierPharmacy)
                .FirstOrDefaultAsync(o => o.Id == id && o.IsB2BOrder);

            if (order == null)
            {
                return NotFound();
            }

            // Platform admins oversee every branch; staff may only view invoices of their own counterparty role.
            var isAdmin = User.IsInRole(ApplicationRoles.Admin);
            if (!isAdmin && callerPharmacyId != order.PharmacyId && callerPharmacyId != order.SupplierPharmacyId)
            {
                return Forbid();
            }

            var model = new B2BInvoiceViewModel
            {
                OrderId = order.Id,
                OrderNumber = order.OrderNumber,
                IssuedAt = order.CreatedAt,
                Notes = order.Notes,
                BuyerPharmacyName = order.Pharmacy?.Name ?? "—",
                BuyerAddress = order.Pharmacy != null ? $"{order.Pharmacy.Address}, {order.Pharmacy.City}" : "—",
                BuyerLicenseNumber = order.Pharmacy?.LicenseNumber ?? "—",
                SellerPharmacyName = order.SupplierPharmacy?.Name ?? "—",
                SellerAddress = order.SupplierPharmacy != null ? $"{order.SupplierPharmacy.Address}, {order.SupplierPharmacy.City}" : "—",
                SellerLicenseNumber = order.SupplierPharmacy?.LicenseNumber ?? "—",
                Subtotal = order.Subtotal,
                Tax = order.Tax,
                TotalPaid = order.TotalAmount,
                PaymentStatus = order.PaymentStatus,
                Lines = order.OrderItems.Select(oi => new B2BInvoiceLineViewModel
                {
                    MedicineName = oi.Medicine != null
                        ? $"{oi.Medicine.BrandName} ({oi.Medicine.GenericName})"
                        : "Unknown medicine",
                    BatchNumber = oi.Batch?.BatchNumber ?? "—",
                    ExpiryDate = oi.Batch?.ExpiryDate ?? DateTime.UtcNow,
                    Quantity = oi.Quantity,
                    UnitPrice = oi.UnitPrice,
                    LineTotal = oi.TotalPrice
                }).ToList()
            };

            return View(model);
        }

        // POST: /B2B/RequestTransfer
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RequestTransfer([FromBody] B2BTransferFormViewModel form)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(new { success = false, message = "Invalid transfer request." });
            }

            // Never trust the browser for the tenant identity.
            var (success, message, orderId, orderNumber) = await _b2bService.CreateB2BOrderFromMedicinesAsync(
                purchaserPharmacyId: this.ResolvePharmacyId(),
                supplierPharmacyId: form.SupplierPharmacyId,
                lines: new[] { (form.MedicineId, form.Quantity) },
                shippingAddress: string.IsNullOrWhiteSpace(form.DeliveryNotes) ? "Emergency inter-pharmacy transfer" : form.DeliveryNotes.Trim(),
                notes: "EMERGENCY STOCK TRANSFER" + (string.IsNullOrWhiteSpace(form.Reason) ? string.Empty : $" - {form.Reason.Trim()}"),
                createPaymentLedgerEntry: false);

            if (!success)
            {
                return BadRequest(new { success = false, message });
            }

            return Json(new { success = true, message, orderId, orderNumber });
        }
    }
}
