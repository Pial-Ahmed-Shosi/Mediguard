using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using MediGuard.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace MediGuard.Services
{
    public class SupabaseStorageService : IFileStorageService
    {
        private readonly HttpClient _httpClient;
        private readonly ApplicationDbContext _context;
        private readonly IConfiguration _configuration;

        public SupabaseStorageService(HttpClient httpClient, ApplicationDbContext context, IConfiguration configuration)
        {
            _httpClient = httpClient;
            _context = context;
            _configuration = configuration;
        }

        public async Task<string> UploadPrescriptionAsync(
            IFormFile file,
            Guid pharmacyId,
            Guid orderId,
            string? customerId = null,
            string? customerNote = null)
        {
            (string extension, string mimeType) = PrescriptionUploadRules.Validate(
                file,
                PrescriptionUploadRules.MaxPrescriptionSizeBytes,
                PrescriptionUploadRules.AllowedDocumentMimeTypes,
                "prescription");

            string relativePath = $"prescriptions/{pharmacyId}/{orderId}_{Guid.NewGuid()}{extension}";

            string supabaseUrl = _configuration["Supabase:Url"]?.TrimEnd('/')
                ?? throw new InvalidOperationException("Supabase:Url is missing in configuration.");
            string apiKey = _configuration["Supabase:ApiKey"]
                ?? throw new InvalidOperationException("Supabase:ApiKey is missing in configuration.");
            string bucketName = _configuration["Supabase:BucketName"] ?? "prescriptions";

            string uploadUrl = $"{supabaseUrl}/storage/v1/object/{bucketName}/{relativePath}";

            using var request = new HttpRequestMessage(HttpMethod.Post, uploadUrl);
            request.Headers.Add("apikey", apiKey);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

            await using var stream = file!.OpenReadStream();
            using var content = new StreamContent(stream);
            content.Headers.ContentType = new MediaTypeHeaderValue(mimeType);
            request.Content = content;

            var response = await _httpClient.SendAsync(request);

            if (!response.IsSuccessStatusCode)
            {
                string errorResponseBody = await response.Content.ReadAsStringAsync();
                throw new HttpRequestException($"Failed to upload file to Supabase Storage. Status: {response.StatusCode}, Details: {errorResponseBody}");
            }

            var prescription = PrescriptionUploadRules.NewRecord(
                pharmacyId, orderId, customerId, customerNote, relativePath, extension);

            _context.Prescriptions.Add(prescription);
            await _context.SaveChangesAsync();

            return relativePath;
        }
    }
}
