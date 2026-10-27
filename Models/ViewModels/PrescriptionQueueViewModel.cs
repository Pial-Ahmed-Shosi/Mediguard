using System;
using System.Collections.Generic;

namespace MediGuard.Models.ViewModels
{
    public class PrescriptionQueueViewModel
    {
        public string StatusFilter { get; set; } = "PENDING";
        public List<PrescriptionQueueItemViewModel> Items { get; set; } = new();

        public int PendingCount { get; set; }
        public int ApprovedCount { get; set; }
        public int RejectedCount { get; set; }

        public int TotalCount => PendingCount + ApprovedCount + RejectedCount;
    }

    public class PrescriptionQueueItemViewModel
    {
        public Guid PrescriptionId { get; set; }
        public Guid OrderId { get; set; }
        public string OrderNumber { get; set; } = string.Empty;
        public string Status { get; set; } = "PENDING";
        public string FileType { get; set; } = "jpg";
        public DateTime UploadedAt { get; set; }

        public string CustomerName { get; set; } = string.Empty;
        public string CustomerPhone { get; set; } = string.Empty;
        public string OrderStatus { get; set; } = string.Empty;
        public decimal TotalAmount { get; set; }
        public int ItemCount { get; set; }
        public string MedicineSummary { get; set; } = string.Empty;
        public string? RejectionReason { get; set; }
    }
}
