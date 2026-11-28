using System;
using System.Collections.Generic;
using System.Linq;

namespace MediGuard.Models.ViewModels
{
    public class MyPrescriptionsViewModel
    {
        public List<MyPrescriptionItemViewModel> Items { get; set; } = new();
        public List<AwaitingPrescriptionOrderViewModel> AwaitingUpload { get; set; } = new();

        public int PendingCount => Items.Count(i => StatusKey(i.Status) == "PENDING");
        public int ApprovedCount => Items.Count(i => StatusKey(i.Status) == "APPROVED");
        public int RejectedCount => Items.Count(i => StatusKey(i.Status) == "REJECTED");

        private static string StatusKey(string? status) => (status ?? string.Empty).Trim().ToUpperInvariant() switch
        {
            "APPROVED" => "APPROVED",
            "REJECTED" => "REJECTED",
            _ => "PENDING",
        };
    }

    public class MyPrescriptionItemViewModel
    {
        public Guid PrescriptionId { get; set; }
        public Guid OrderId { get; set; }
        public string OrderNumber { get; set; } = string.Empty;
        public string? Status { get; set; }
        public string UploadedText { get; set; } = string.Empty;
        public string? ReviewedText { get; set; }
        public string? PharmacistNote { get; set; }
        public string? CustomerNote { get; set; }
        public string? FileUrl { get; set; }
        public string? FileType { get; set; }

        public string StatusLabel => StatusKeyStatic(Status) switch
        {
            "APPROVED" => "Approved",
            "REJECTED" => "Rejected",
            _ => "Under review",
        };

        public string StatusBadge => StatusKeyStatic(Status) switch
        {
            "APPROVED" => "text-bg-success",
            "REJECTED" => "text-bg-danger",
            _ => "text-bg-warning",
        };

        public bool IsPdf => string.Equals(FileType, "pdf", StringComparison.OrdinalIgnoreCase);

        private static string StatusKeyStatic(string? status) => (status ?? string.Empty).Trim().ToUpperInvariant() switch
        {
            "APPROVED" => "APPROVED",
            "REJECTED" => "REJECTED",
            _ => "PENDING",
        };
    }

    public class AwaitingPrescriptionOrderViewModel
    {
        public Guid OrderId { get; set; }
        public string OrderNumber { get; set; } = string.Empty;
        public string PharmacyName { get; set; } = string.Empty;
        public string PlacedText { get; set; } = string.Empty;
    }
}
