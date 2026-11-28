using System;
using System.Collections.Generic;

namespace MediGuard.Models.ViewModels
{
    /// <summary>
    /// Platform-wide snapshot for the administrator landing page. Every figure is
    /// aggregated across all tenants, unlike the branch-scoped dashboards.
    /// </summary>
    public class AdminOverviewViewModel
    {
        public IReadOnlyList<DashboardKpi> Kpis { get; set; } = Array.Empty<DashboardKpi>();

        public IReadOnlyList<AdminPharmacyRow> Pharmacies { get; set; } = Array.Empty<AdminPharmacyRow>();

        public IReadOnlyList<AdminRoleCount> Roles { get; set; } = Array.Empty<AdminRoleCount>();

        public IReadOnlyList<AdminOrderRow> RecentOrders { get; set; } = Array.Empty<AdminOrderRow>();

        public int MediPlusActiveCount { get; set; }
    }

    public class AdminPharmacyRow
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? City { get; set; }
        public string? LicenseNumber { get; set; }
        public bool IsOpen { get; set; }
        public bool IsMediPlusActive { get; set; }
        public int StaffCount { get; set; }
        public int OrderCount { get; set; }
        public decimal Revenue { get; set; }
    }

    public class AdminRoleCount
    {
        public string Role { get; set; } = string.Empty;
        public int Count { get; set; }
        public int ActiveCount { get; set; }
    }

    public class AdminOrderRow
    {
        public string OrderNumber { get; set; } = string.Empty;
        public string PharmacyName { get; set; } = string.Empty;
        public decimal TotalAmount { get; set; }
        public string? OrderStatus { get; set; }
        public string PaymentStatus { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
    }
}
