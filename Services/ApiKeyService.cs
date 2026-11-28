using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using MediGuard.Data;
using MediGuard.Models;
using Microsoft.EntityFrameworkCore;

namespace MediGuard.Services
{
    public class ApiKeyService : IApiKeyService
    {
        private const string KeyPrefixToken = "mg_b2b_live_";

        private readonly ApplicationDbContext _context;

        public ApiKeyService(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<(string RawKey, string KeyPrefix)> GenerateApiKeyAsync(Guid pharmacyId)
        {
            // 256 bits of entropy from a CSPRNG; the raw key is never persisted.
            var rawKey = KeyPrefixToken + Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
            var keyPrefix = rawKey[..16]; // e.g. "mg_b2b_live_a1b2"

            // A pharmacy holds at most one active key: regenerating supersedes the old one.
            var existingKeys = await _context.PharmacyApiKeys
                .Where(k => k.PharmacyId == pharmacyId && k.IsActive)
                .ToListAsync();

            foreach (var key in existingKeys)
            {
                key.IsActive = false;
            }

            _context.PharmacyApiKeys.Add(new PharmacyApiKey
            {
                Id = Guid.NewGuid(),
                PharmacyId = pharmacyId,
                KeyPrefix = keyPrefix,
                ApiKeyHash = HashKey(rawKey),
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            });

            await _context.SaveChangesAsync();
            return (rawKey, keyPrefix);
        }

        public async Task RevokeKeyAsync(Guid pharmacyId)
        {
            var activeKeys = await _context.PharmacyApiKeys
                .Where(k => k.PharmacyId == pharmacyId && k.IsActive)
                .ToListAsync();

            foreach (var key in activeKeys)
            {
                key.IsActive = false;
            }

            await _context.SaveChangesAsync();
        }

        /// <summary>Lowercase hex SHA-256 digest; matches the lookup performed by ApiKeyAuthorizeFilter.</summary>
        public static string HashKey(string rawKey)
        {
            var digest = SHA256.HashData(Encoding.UTF8.GetBytes(rawKey));
            return Convert.ToHexString(digest).ToLowerInvariant();
        }
    }
}
