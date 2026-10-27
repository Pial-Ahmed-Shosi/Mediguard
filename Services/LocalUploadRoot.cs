using System;
using System.IO;
using Microsoft.AspNetCore.Hosting;

namespace MediGuard.Services
{
    /// <summary>
    /// Resolves uploaded files below App_Data/uploads. That folder sits outside wwwroot, so the
    /// static file server cannot reach it; only the paths returned here can be read.
    /// </summary>
    public static class LocalUploadRoot
    {
        public static string For(IWebHostEnvironment environment)
        {
            return Path.Combine(environment.ContentRootPath, "App_Data", "uploads");
        }

        /// <summary>Returns the absolute path for a relative upload name, or throws if it escapes the root.</summary>
        public static string Resolve(string root, string relativeName)
        {
            if (string.IsNullOrWhiteSpace(relativeName))
            {
                throw new ArgumentException("An upload path is required.", nameof(relativeName));
            }

            string candidate = Path.GetFullPath(Path.Combine(root, relativeName.Replace('\\', '/')));
            string normalizedRoot = Path.GetFullPath(root);
            if (!candidate.StartsWith(normalizedRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                throw new UnauthorizedAccessException("The requested file is outside the upload folder.");
            }

            return candidate;
        }

        public static string? TryResolve(string root, string relativeName)
        {
            try
            {
                return Resolve(root, relativeName);
            }
            catch (ArgumentException)
            {
                return null;
            }
            catch (UnauthorizedAccessException)
            {
                return null;
            }
        }
    }
}
