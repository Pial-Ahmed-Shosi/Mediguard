using System;
using System.IO;
using System.Threading.Tasks;
using MediGuard.Data;
using MediGuard.Models;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace MediGuard.Services
{
    /// <summary>
    /// Keeps prescription copies on the application server under App_Data/uploads/prescriptions.
    /// Used when Supabase Storage is unavailable, and read back by /Prescription/Document/{id}.
    /// </summary>
    public class LocalStorageService : IFileStorageService
    {
        public const string PathPrefix = "local/";

        private readonly ApplicationDbContext _context;
        private readonly string _uploadRoot;

        public LocalStorageService(ApplicationDbContext context, IWebHostEnvironment environment)
        {
            _context = context;
            _uploadRoot = LocalUploadRoot.For(environment);
        }

        public async Task<string> UploadPrescriptionAsync(
            IFormFile file,
            Guid pharmacyId,
            Guid orderId,
            string? customerId = null,
            string? customerNote = null)
        {
            (string extension, _) = PrescriptionUploadRules.Validate(
                file,
                PrescriptionUploadRules.MaxPrescriptionSizeBytes,
                PrescriptionUploadRules.AllowedDocumentMimeTypes,
                "prescription");

            // The database keeps the "local/" marker; the file itself sits directly under the uploads root.
            string relativePath = $"{PathPrefix}prescriptions/{pharmacyId}/{orderId}_{Guid.NewGuid()}{extension}";
            string fullPath = LocalUploadRoot.Resolve(_uploadRoot, relativePath.Substring(PathPrefix.Length));

            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
            await using var source = file!.OpenReadStream();
            await using var target = File.Create(fullPath);
            await source.CopyToAsync(target);

            var prescription = PrescriptionUploadRules.NewRecord(
                pharmacyId, orderId, customerId, customerNote, relativePath, extension);

            _context.Prescriptions.Add(prescription);
            await _context.SaveChangesAsync();

            return relativePath;
        }

        /// <summary>Opens a stored document for serving. Returns null when the record was never stored locally.</summary>
        public string? OpenRead(string? storedPath)
        {
            if (string.IsNullOrWhiteSpace(storedPath) || !storedPath.StartsWith(PathPrefix, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            string? fullPath = LocalUploadRoot.TryResolve(_uploadRoot, storedPath.Substring(PathPrefix.Length));
            return fullPath != null && File.Exists(fullPath) ? fullPath : null;
        }
    }
}
