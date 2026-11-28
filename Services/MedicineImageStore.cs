using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace MediGuard.Services
{
    /// <summary>
    /// Stores medicine product pictures on the application server and serves them through
    /// /Files/medicines/{name}. Files are written under App_Data/uploads/medicines.
    /// </summary>
    public interface IMedicineImageStore
    {
        /// <summary>Returns the site-relative URL to store on the medicine record.</summary>
        Task<string> UploadAsync(IFormFile? file, Guid medicineId);

        Task DeleteAsync(string? imageUrl);
    }

    public class LocalMedicineImageStore : IMedicineImageStore
    {
        private readonly string _uploadRoot;

        public LocalMedicineImageStore(IWebHostEnvironment environment)
        {
            _uploadRoot = LocalUploadRoot.For(environment);
        }

        public async Task<string> UploadAsync(IFormFile? file, Guid medicineId)
        {
            (string extension, _) = PrescriptionUploadRules.Validate(
                file,
                PrescriptionUploadRules.MaxMedicineImageSizeBytes,
                PrescriptionUploadRules.AllowedImageMimeTypes,
                "medicine image");

            string fileName = $"medicines/{medicineId:N}_{Guid.NewGuid():N}{extension}";
            string fullPath = LocalUploadRoot.Resolve(_uploadRoot, fileName);

            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(fullPath)!);
            await using var stream = file!.OpenReadStream();
            await using var target = System.IO.File.Create(fullPath);
            await stream.CopyToAsync(target);

            return $"/Files/{fileName}";
        }

        public async Task DeleteAsync(string? imageUrl)
        {
            if (string.IsNullOrWhiteSpace(imageUrl) || !imageUrl.StartsWith("/Files/medicines/", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            string fileName = imageUrl.Substring("/Files/".Length).Split('?', '#')[0];
            string fullPath = LocalUploadRoot.Resolve(_uploadRoot, fileName);

            if (System.IO.File.Exists(fullPath))
            {
                System.IO.File.Delete(fullPath);
            }

            await Task.CompletedTask;
        }
    }
}
