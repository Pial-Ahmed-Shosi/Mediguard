using MediGuard.Filters;
using Microsoft.AspNetCore.Mvc;

namespace MediGuard.Attributes
{
    /// <summary>
    /// Gates B2B REST API endpoints with a partner API key
    /// (<c>X-MediGuard-API-Key</c> header) instead of the cookie session.
    /// Apply to controllers or actions; enforcement lives in <see cref="ApiKeyAuthorizeFilter"/>.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
    public class ApiKeyAuthorizeAttribute : TypeFilterAttribute
    {
        public ApiKeyAuthorizeAttribute() : base(typeof(ApiKeyAuthorizeFilter))
        {
        }
    }
}
