using System;
using System.Threading.Tasks;

namespace MediGuard.Services
{
    /// <summary>
    /// Lifecycle management for B2B partner API keys (Medi+ B2B Module).
    /// Keys are stored as SHA-256 hashes only; the raw key is returned once
    /// at generation time and is never recoverable afterwards.
    /// </summary>
    public interface IApiKeyService
    {
        /// <summary>
        /// Generates a new raw key ("mg_b2b_live_..."), deactivates any previous
        /// active keys for the pharmacy, and persists the hashed record.
        /// Returns the raw key together with its display prefix.
        /// </summary>
        Task<(string RawKey, string KeyPrefix)> GenerateApiKeyAsync(Guid pharmacyId);

        /// <summary>Deactivates every active key for the pharmacy.</summary>
        Task RevokeKeyAsync(Guid pharmacyId);
    }
}
