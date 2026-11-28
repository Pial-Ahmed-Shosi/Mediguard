using System;
using System.Collections.Generic;
using System.IO;
using MediGuard.Models;
using Microsoft.AspNetCore.Http;

namespace MediGuard.Services
{
    /// <summary>
    /// Shared validation and record construction for uploaded documents, so every storage
    /// provider applies the same rules.
    /// </summary>
    public static class PrescriptionUploadRules
    {
        public const long MaxPrescriptionSizeBytes = 5 * 1024 * 1024;
        public const long MaxAvatarSizeBytes = 2 * 1024 * 1024;
        public const long MaxMedicineImageSizeBytes = 2 * 1024 * 1024;

        public static readonly Dictionary<string, string> AllowedDocumentMimeTypes = new(StringComparer.OrdinalIgnoreCase)
        {
            { ".jpg", "image/jpeg" },
            { ".jpeg", "image/jpeg" },
            { ".png", "image/png" },
            { ".pdf", "application/pdf" }
        };

        public static readonly Dictionary<string, string> AllowedImageMimeTypes = new(StringComparer.OrdinalIgnoreCase)
        {
            { ".jpg", "image/jpeg" },
            { ".jpeg", "image/jpeg" },
            { ".png", "image/png" }
        };

        /// <summary>Returns the lower-cased extension and expected MIME type, or throws with a customer-facing reason.</summary>
        public static (string Extension, string MimeType) Validate(
            IFormFile? file,
            long maxSizeBytes,
            Dictionary<string, string> allowedTypes,
            string kind)
        {
            if (file == null || file.Length == 0)
            {
                throw new ArgumentException($"No {kind} file was provided for upload.");
            }

            if (file.Length > maxSizeBytes)
            {
                throw new ArgumentException($"File size exceeds the maximum allowed limit of {maxSizeBytes / (1024 * 1024)} MB.");
            }

            string extension = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (string.IsNullOrEmpty(extension) || !allowedTypes.ContainsKey(extension))
            {
                throw new ArgumentException($"Invalid file extension '{extension}'. Allowed extensions are: {string.Join(", ", allowedTypes.Keys)}.");
            }

            string expectedMimeType = allowedTypes[extension];
            if (!string.Equals(file.ContentType, expectedMimeType, StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException($"MIME type mismatch. Provided '{file.ContentType}', expected '{expectedMimeType}' for {extension}.");
            }

            return (extension, expectedMimeType);
        }

        public static Prescription NewRecord(
            Guid pharmacyId,
            Guid orderId,
            string? customerId,
            string? customerNote,
            string storedPath,
            string extension)
        {
            return new Prescription
            {
                Id = Guid.NewGuid(),
                PharmacyId = pharmacyId,
                OrderId = orderId,
                CustomerId = customerId,
                CustomerNote = string.IsNullOrWhiteSpace(customerNote) ? null : customerNote.Trim(),
                FilePath = storedPath,
                FileType = extension.TrimStart('.'),
                // "PENDING" is the status the pharmacist review queue filters on.
                Status = "PENDING",
                CreatedAt = DateTime.UtcNow
            };
        }
    }
}
