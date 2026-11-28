using MediGuard.Data;
using MediGuard.Middlewares;
using MediGuard.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace MediGuard.Filters
{
    /// <summary>
    /// Authorizes B2B API calls via the <c>X-MediGuard-API-Key</c> header:
    /// missing header → 401, unknown/inactive key or B2B-disabled pharmacy → 403.
    /// On success the owning pharmacy id is placed in <c>HttpContext.Items["PharmacyId"]</c>
    /// (same key as <see cref="Middlewares.TenantRbacMiddleware.PharmacyIdKey"/>) so tenant-scoped
    /// controllers resolve it through the usual <c>ResolvePharmacyId()</c> helper.
    /// </summary>
    public class ApiKeyAuthorizeFilter : IAsyncAuthorizationFilter
    {
        public const string ApiKeyHeaderName = "X-MediGuard-API-Key";

        private readonly ApplicationDbContext _context;

        public ApiKeyAuthorizeFilter(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
        {
            var httpContext = context.HttpContext;

            // 1. The key must be present in the header.
            if (!httpContext.Request.Headers.TryGetValue(ApiKeyHeaderName, out var rawKey)
                || string.IsNullOrWhiteSpace(rawKey))
            {
                context.Result = new UnauthorizedObjectResult(new { success = false, message = "Missing X-MediGuard-API-Key header." });
                return;
            }

            // 2. Look the key up by hash only - the raw key is never stored.
            var hash = ApiKeyService.HashKey(rawKey.ToString());
            var keyRecord = await _context.PharmacyApiKeys
                .Include(k => k.Pharmacy)
                .FirstOrDefaultAsync(k => k.ApiKeyHash == hash && k.IsActive);

            // 3. Unknown/inactive key, or the partner's B2B access is not active.
            if (keyRecord == null || keyRecord.Pharmacy == null
                || !keyRecord.Pharmacy.IsB2BEnabled
                || !string.Equals(keyRecord.Pharmacy.B2BStatus, "ACTIVE", StringComparison.OrdinalIgnoreCase))
            {
                context.Result = new ObjectResult(new { success = false, message = "Invalid, revoked, or non-activated B2B API key." })
                {
                    StatusCode = StatusCodes.Status403Forbidden
                };
                return;
            }

            // 4. Touch last usage and expose the tenant to the endpoint.
            keyRecord.LastUsedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            httpContext.Items[TenantRbacMiddleware.PharmacyIdKey] = keyRecord.PharmacyId;
        }
    }
}
