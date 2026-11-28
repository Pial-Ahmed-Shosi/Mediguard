using System;
using Microsoft.AspNetCore.Mvc;
using MediGuard.Middlewares;

namespace MediGuard.Extensions
{
    public static class TenantExtensions
    {
        /// <summary>
        /// Resolves the tenant the signed-in user belongs to. The value set by
        /// <see cref="TenantRbacMiddleware"/> is authoritative; the auth cookie claim is the fallback.
        /// Never falls back to the user id, which would leak another tenant's rows.
        /// </summary>
        public static Guid ResolvePharmacyId(this ControllerBase controller)
        {
            if (controller.HttpContext.Items[TenantRbacMiddleware.PharmacyIdKey] is Guid contextId
                && contextId != Guid.Empty)
            {
                return contextId;
            }

            var claimValue = controller.User.FindFirst(TenantRbacMiddleware.PharmacyIdKey)?.Value;
            return Guid.TryParse(claimValue, out var pharmacyId) ? pharmacyId : Guid.Empty;
        }
    }
}
