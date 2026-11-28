using System;
using System.Threading;
using System.Threading.Tasks;

namespace MediGuard.Services
{
    public interface INotificationService
    {
        Task CreateOrUpdateExpiryNotificationAsync(
            Guid pharmacyId,
            Guid batchId,
            string batchNumber,
            string medicineName,
            DateTime expiryDate,
            string urgencyLevel,
            CancellationToken cancellationToken);

        Task CreateOrUpdateStockNotificationAsync(
            Guid pharmacyId,
            Guid batchId,
            string batchNumber,
            string medicineName,
            int remainingQuantity,
            int threshold,
            CancellationToken cancellationToken);

        /// <summary>Marks a batch's open stock alerts read once the batch has recovered.</summary>
        Task ResolveStockNotificationsAsync(Guid pharmacyId, Guid batchId, CancellationToken cancellationToken);
    }
}
