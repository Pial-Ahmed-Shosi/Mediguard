using System;
using System.Threading.Tasks;
using MediGuard.Models.ViewModels;

namespace MediGuard.Services
{
    public interface IDashboardService
    {
        /// <summary>
        /// Builds the KPI set for one user. pharmacyId is null for customers and platform
        /// admins, whose metrics are not scoped to a single branch.
        /// </summary>
        Task<DashboardSummaryViewModel> GetDashboardDataAsync(string userId, Guid? pharmacyId, string role);

        void InvalidateDashboardCache(string userId, Guid? pharmacyId);

        Task<ExpiryAlertsViewModel> GetExpiryAndShortageAlertsAsync(Guid pharmacyId);
    }
}
