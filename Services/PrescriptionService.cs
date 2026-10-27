using System;
using System.Threading.Tasks;
using MediGuard.Data;
using MediGuard.Models;
using Microsoft.EntityFrameworkCore;

namespace MediGuard.Services
{
    public class PrescriptionService : IPrescriptionService
    {
        private readonly ApplicationDbContext _context;

        public PrescriptionService(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task ApprovePrescriptionAsync(Guid prescriptionId, string currentUserId, string? note = null)
        {
            var prescription = await _context.Prescriptions
                .FirstOrDefaultAsync(p => p.Id == prescriptionId);

            if (prescription == null)
            {
                throw new KeyNotFoundException($"Prescription with ID '{prescriptionId}' was not found.");
            }

            var now = DateTime.UtcNow;

            prescription.Status = "APPROVED";
            prescription.VerifiedById = currentUserId;
            prescription.VerifiedAt = now;
            prescription.RejectionReason = null;
            prescription.Notes = TrimNote(note);
            prescription.UpdatedAt = now;

            if (prescription.OrderId != Guid.Empty)
            {
                var order = await _context.Orders.FirstOrDefaultAsync(o => o.Id == prescription.OrderId);
                if (order != null)
                {
                    // OrderStatus is the column the queue, dashboard and POS read.
                    order.OrderStatus = OrderStatuses.Approved;
                    order.Status = OrderStatuses.Approved;
                    order.DeliveryStatus = OrderDeliveryStatuses.Pending;
                    order.UpdatedAt = now;
                }
            }

            await _context.SaveChangesAsync();
        }

        public async Task RejectPrescriptionAsync(Guid prescriptionId, string reason, string? note = null, string? verifierId = null)
        {
            if (string.IsNullOrWhiteSpace(reason))
            {
                throw new ArgumentException("A non-empty rejection reason is required.", nameof(reason));
            }

            var prescription = await _context.Prescriptions
                .FirstOrDefaultAsync(p => p.Id == prescriptionId);

            if (prescription == null)
            {
                throw new KeyNotFoundException($"Prescription with ID '{prescriptionId}' was not found.");
            }

            var now = DateTime.UtcNow;

            prescription.Status = "REJECTED";
            prescription.RejectionReason = reason.Trim();
            prescription.Notes = TrimNote(note);
            if (!string.IsNullOrWhiteSpace(verifierId))
            {
                prescription.VerifiedById = verifierId;
            }
            prescription.VerifiedAt = now;
            prescription.UpdatedAt = now;

            if (prescription.OrderId != Guid.Empty)
            {
                var order = await _context.Orders.FirstOrDefaultAsync(o => o.Id == prescription.OrderId);
                if (order != null)
                {
                    order.OrderStatus = OrderStatuses.Cancelled;
                    order.Status = OrderStatuses.Cancelled;
                    order.DeliveryStatus = OrderDeliveryStatuses.Cancelled;
                    order.UpdatedAt = now;
                }
            }

            await _context.SaveChangesAsync();
        }

        private static string? TrimNote(string? note)
        {
            var trimmed = note?.Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                return null;
            }

            return trimmed.Length > 1000 ? trimmed[..1000] : trimmed;
        }
    }
}
