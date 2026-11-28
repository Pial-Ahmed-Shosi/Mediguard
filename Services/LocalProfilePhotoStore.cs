using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace MediGuard.Services
{
    /// <summary>
    /// Stores profile pictures on the application server and serves them through
    /// /Files/Avatar/{name}. Files are written under App_Data/uploads/avatars.
    /// </summary>
    public interface IProfilePhotoStore
    {
        /// <summary>Returns the site-relative URL to store on the user record.</summary>
        Task<string> UploadAsync(IFormFile? file, string userId);

        Task DeleteAsync(string? photoUrl);
    }

    public class LocalProfilePhotoStore : IProfilePhotoStore
    {
        private readonly string _avatarsRoot;

        public LocalProfilePhotoStore(IWebHostEnvironment environment)
        {
            _avatarsRoot = LocalUploadRoot.For(environment);
        }

        public async Task<string> UploadAsync(IFormFile? file, string userId)
        {
            (string extension, _) = PrescriptionUploadRules.Validate(
                file,
                PrescriptionUploadRules.MaxAvatarSizeBytes,
                PrescriptionUploadRules.AllowedImageMimeTypes,
                "profile photo");

            if (!Guid.TryParse(userId, out var userGuid))
            {
                userGuid = Guid.NewGuid();
            }

            string fileName = $"avatars/{userGuid:N}_{Guid.NewGuid():N}{extension}";
            string fullPath = LocalUploadRoot.Resolve(_avatarsRoot, fileName);

            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(fullPath)!);
            await using var stream = file!.OpenReadStream();
            await using var target = System.IO.File.Create(fullPath);
            await stream.CopyToAsync(target);

            return $"/Files/{fileName}";
        }

        public async Task DeleteAsync(string? photoUrl)
        {
            if (string.IsNullOrWhiteSpace(photoUrl) || !photoUrl.StartsWith("/Files/avatars/", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            string fileName = photoUrl.Substring("/Files/".Length).Split('?', '#')[0];
            string fullPath = LocalUploadRoot.Resolve(_avatarsRoot, fileName);

            if (System.IO.File.Exists(fullPath))
            {
                System.IO.File.Delete(fullPath);
            }

            await Task.CompletedTask;
        }
    }
}
