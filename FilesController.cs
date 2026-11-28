using System;
using System.IO;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using MediGuard.Services;

namespace MediGuard.Controllers
{
    /// <summary>
    /// Streams profile pictures saved by <see cref="LocalProfilePhotoStore"/>. They live under
    /// App_Data/uploads, outside wwwroot, so this is the only way to reach them. Medicine photos
    /// saved by <see cref="LocalMedicineImageStore"/> are served the same way, but anonymously
    /// so storefront visitors can see product images without signing in.
    /// </summary>
    [Authorize]
    public class FilesController : Controller
    {
        private readonly string _uploadRoot;

        public FilesController(IWebHostEnvironment environment)
        {
            _uploadRoot = LocalUploadRoot.For(environment);
        }

        [HttpGet("Files/avatars/{fileName}")]
        public IActionResult Avatar(string fileName)
        {
            var fullPath = LocalUploadRoot.TryResolve(_uploadRoot, $"avatars/{fileName}");
            if (fullPath == null || !System.IO.File.Exists(fullPath))
            {
                return NotFound();
            }

            var contentType = Path.GetExtension(fullPath).ToLowerInvariant() switch
            {
                ".png" => "image/png",
                ".jpg" or ".jpeg" => "image/jpeg",
                _ => "application/octet-stream",
            };

            Response.Headers["Cache-Control"] = "private, max-age=86400";
            return PhysicalFile(fullPath, contentType);
        }

        [AllowAnonymous]
        [HttpGet("Files/medicines/{fileName}")]
        public IActionResult MedicineImage(string fileName)
        {
            var fullPath = LocalUploadRoot.TryResolve(_uploadRoot, $"medicines/{fileName}");
            if (fullPath == null || !System.IO.File.Exists(fullPath))
            {
                return NotFound();
            }

            var contentType = Path.GetExtension(fullPath).ToLowerInvariant() switch
            {
                ".png" => "image/png",
                ".jpg" or ".jpeg" => "image/jpeg",
                _ => "application/octet-stream",
            };

            Response.Headers["Cache-Control"] = "public, max-age=86400";
            return PhysicalFile(fullPath, contentType);
        }
    }
}
