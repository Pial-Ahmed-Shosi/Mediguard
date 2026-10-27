using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MediGuard.Models.ViewModels;

namespace MediGuard.Services
{
    public interface IUserService
    {
        /// <summary>
        /// Staff directory. A null <paramref name="pharmacyId"/> means platform scope
        /// (every branch) and is only used by admins.
        /// </summary>
        Task<StaffPagedListViewModel> GetStaffListAsync(Guid? pharmacyId, string search, string roleFilter, string statusFilter, int page, int pageSize = 10);
        Task<(bool Success, string Message, string? TempPassword)> CreateStaffAsync(Guid pharmacyId, CreateStaffViewModel model);
        Task<StaffPermissionsViewModel?> GetPermissionsAsync(Guid? pharmacyId, string userId);
        Task<(bool Success, string Message)> UpdatePermissionsAsync(
            Guid? pharmacyId, string userId, List<string> permissionCodes, List<string> revokedCodes);
    }
}
