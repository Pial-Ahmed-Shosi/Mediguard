using System;
using System.Threading.Tasks;
using MediGuard.Models.ViewModels;

namespace MediGuard.Services
{
    public interface ICartService
    {
        Task<CartViewModel> GetCartAsync(string userId);
        Task<CartOperationResult> AddAsync(string userId, Guid productId, int quantity);
        Task<CartOperationResult> SetQuantityAsync(string userId, Guid lineId, int quantity);
        Task<CartOperationResult> RemoveAsync(string userId, Guid lineId);
        Task<CartOperationResult> ClearAsync(string userId);
        Task<int> GetItemCountAsync(string userId);
    }
}
