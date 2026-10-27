using System;
using System.IO;
using System.Linq;

namespace MediGuard.Services
{
    /// <summary>
    /// Turns the stored prescription file path into a URL the browser can load.
    /// </summary>
    public static class PrescriptionDocumentLink
    {
        public static string? Resolve(string? storedPath, Guid prescriptionId, string? supabaseUrl, string? bucketName)
        {
            if (string.IsNullOrWhiteSpace(storedPath)) return null;

            var path = storedPath.Trim();

            if (Uri.TryCreate(path, UriKind.Absolute, out var absolute) &&
                (absolute.Scheme == Uri.UriSchemeHttp || absolute.Scheme == Uri.UriSchemeHttps))
            {
                return path;
            }

            // Documents kept on this server are streamed by an action that checks who is asking.
            if (path.StartsWith(LocalStorageService.PathPrefix, StringComparison.OrdinalIgnoreCase))
            {
                return prescriptionId == Guid.Empty ? null : $"/Prescription/Document/{prescriptionId}";
            }

            var normalized = path.Replace('\\', '/').TrimStart('/');

            // Paths stored with a leading slash are served by this app (e.g. seeded demo documents).
            if (path.StartsWith('/'))
            {
                return path;
            }

            var encoded = string.Join("/", normalized.Split('/', StringSplitOptions.RemoveEmptyEntries)
                                                     .Select(Uri.EscapeDataString));

            if (!string.IsNullOrWhiteSpace(supabaseUrl))
            {
                var bucket = string.IsNullOrWhiteSpace(bucketName) ? "prescriptions" : bucketName.Trim();
                return $"{supabaseUrl.TrimEnd('/')}/storage/v1/object/public/{bucket}/{encoded}";
            }

            return "/" + encoded;
        }
    }
}
