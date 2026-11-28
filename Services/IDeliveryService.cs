using System.Collections.Generic;
using System.Threading.Tasks;
using MediGuard.Models.ViewModels;

namespace MediGuard.Services
{
    public interface IDeliveryService
    {
        /// <summary>Dispatches for one rider, bucketed as PENDING (still open), DONE or CANCELLED.</summary>
        Task<IEnumerable<DeliveryDetailsDto>> GetDeliveriesForUserAsync(string deliverymanId, string statusFilter);

        /// <summary>Profile card and counters shown at the top of the rider portal.</summary>
        Task<RiderDashboardViewModel> GetRiderDashboardAsync(string deliverymanId);

        Task<(bool Success, string Message)> UpdateDeliveryStatusAsync(string deliverymanId, UpdateDeliveryStatusDto dto);
    }
}
