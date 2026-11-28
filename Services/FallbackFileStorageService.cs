using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace MediGuard.Services
{
    /// <summary>
    /// Uploads to Supabase Storage first and falls back to the application server when the
    /// bucket rejects or is not reachable, so a prescription is never lost to a storage outage.
    /// </summary>
    public class FallbackFileStorageService : IFileStorageService
    {
        private readonly SupabaseStorageService _supabase;
        private readonly LocalStorageService _local;
        private readonly ILogger<FallbackFileStorageService> _logger;

        public FallbackFileStorageService(
            SupabaseStorageService supabase,
            LocalStorageService local,
            ILogger<FallbackFileStorageService> logger)
        {
            _supabase = supabase;
            _local = local;
            _logger = logger;
        }

        public async Task<string> UploadPrescriptionAsync(
            IFormFile file,
            Guid pharmacyId,
            Guid orderId,
            string? customerId = null,
            string? customerNote = null)
        {
            try
            {
                return await _supabase.UploadPrescriptionAsync(file, pharmacyId, orderId, customerId, customerNote);
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or IOException)
            {
                _logger.LogWarning(ex, "Supabase Storage rejected the prescription upload for order {OrderId}; saving on the application server instead.", orderId);
                return await _local.UploadPrescriptionAsync(file, pharmacyId, orderId, customerId, customerNote);
            }
        }
    }
}
