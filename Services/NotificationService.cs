using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using MediGuard.Data;
using MediGuard.Models;

namespace MediGuard.Services
{
    public class NotificationService : INotificationService
    {
        private readonly ApplicationDbContext _dbContext;

        public NotificationService(ApplicationDbContext dbContext)
        {
            _dbContext = dbContext;
        }

        public async Task CreateOrUpdateExpiryNotificationAsync(
            Guid pharmacyId,
            Guid batchId,
            string batchNumber,
            string medicineName,
            DateTime expiryDate,
            string urgencyLevel,
            CancellationToken cancellationToken)
        {
            string title = urgencyLevel == "CRITICAL"
                ? $"CRITICAL: Medicine Batch Expired ({medicineName})"
                : $"WARNING: Near Expiry Batch Alert ({medicineName})";

            string message = urgencyLevel == "CRITICAL"
                ? $"Batch '{batchNumber}' of '{medicineName}' expired on {expiryDate:yyyy-MM-dd}. Status automatically set to EXPIRED."
                : $"Batch '{batchNumber}' of '{medicineName}' will expire on {expiryDate:yyyy-MM-dd} (within 60 days).";

            await UpsertAsync(pharmacyId, batchId, "EXPIRY_ALERT", urgencyLevel, title, message, cancellationToken);
        }

        public async Task CreateOrUpdateStockNotificationAsync(
            Guid pharmacyId,
            Guid batchId,
            string batchNumber,
            string medicineName,
            int remainingQuantity,
            int threshold,
            CancellationToken cancellationToken)
        {
            bool isOut = remainingQuantity <= 0;

            string title = isOut
                ? $"CRITICAL: Batch out of stock ({medicineName})"
                : $"WARNING: Batch low on stock ({medicineName})";

            string message = isOut
                ? $"Batch '{batchNumber}' of '{medicineName}' has no units left (minimum {threshold}). Restock or write it off."
                : $"Batch '{batchNumber}' of '{medicineName}' is down to {remainingQuantity} unit(s) (minimum {threshold}).";

            await UpsertAsync(pharmacyId, batchId, "LOW_STOCK", isOut ? "CRITICAL" : "WARNING", title, message, cancellationToken);
        }

        public async Task ResolveStockNotificationsAsync(Guid pharmacyId, Guid batchId, CancellationToken cancellationToken)
        {
            var open = await _dbContext.Notifications
                .Where(n => n.PharmacyId == pharmacyId && n.BatchId == batchId
                            && n.Type == "LOW_STOCK" && !n.IsRead)
                .ToListAsync(cancellationToken);

            if (open.Count == 0)
            {
                return;
            }

            var now = DateTime.UtcNow;
            foreach (var notification in open)
            {
                notification.IsRead = true;
                notification.UpdatedAt = now;
            }
        }

        private async Task UpsertAsync(
            Guid pharmacyId,
            Guid batchId,
            string type,
            string urgencyLevel,
            string title,
            string message,
            CancellationToken cancellationToken)
        {
            var existing = await _dbContext.Notifications
                .FirstOrDefaultAsync(n => n.PharmacyId == pharmacyId
                    && n.BatchId == batchId
                    && n.Type == type
                    && n.UrgencyLevel == urgencyLevel
                    && !n.IsRead, cancellationToken);

            if (existing != null)
            {
                existing.Title = title;
                existing.Message = message;
                existing.UpdatedAt = DateTime.UtcNow;
                return;
            }

            await _dbContext.Notifications.AddAsync(new Notification
            {
                PharmacyId = pharmacyId,
                BatchId = batchId,
                Title = title,
                Message = message,
                UrgencyLevel = urgencyLevel,
                Type = type,
                IsRead = false,
                CreatedAt = DateTime.UtcNow
            }, cancellationToken);
        }
    }
}
