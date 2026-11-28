using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace MediGuard.Models.ViewModels
{
    public class CreateStaffViewModel
    {
        [Required(ErrorMessage = "Full name is required.")]
        [MaxLength(150)]
        public string FullName { get; set; } = string.Empty;

        [Required(ErrorMessage = "Email is required.")]
        [EmailAddress(ErrorMessage = "Invalid email format.")]
        public string Email { get; set; } = string.Empty;

        // Pharmacist, Cashier, or Deliveryman
        [Required(ErrorMessage = "Role selection is required.")]
        public string Role { get; set; } = string.Empty;

        [Phone(ErrorMessage = "Invalid phone number format.")]
        public string? Phone { get; set; }

        [Required(ErrorMessage = "Password is required.")]
        [MinLength(6, ErrorMessage = "Password must be at least 6 characters.")]
        public string Password { get; set; } = string.Empty;
    }

    public class StaffUserListItemViewModel
    {
        public string Id { get; set; } = string.Empty; // Identity User Id is string
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Role { get; set; } = string.Empty;
        public string? Phone { get; set; }
        public Guid PharmacyId { get; set; }
        public string? PharmacyName { get; set; }
        public bool IsActive { get; set; }
        public DateTime CreatedAt { get; set; }
        public List<int> AssignedPermissionIds { get; set; } = new();
    }

    // A paginated staff directory plus the filter state that produced it.
    public class StaffPagedListViewModel
    {
        public List<StaffUserListItemViewModel> Users { get; set; } = new();
        public int CurrentPage { get; set; }
        public int TotalPages { get; set; }
        public int TotalItems { get; set; }
        public string Search { get; set; } = string.Empty;
        public string RoleFilter { get; set; } = string.Empty;
        public string StatusFilter { get; set; } = string.Empty;

        // True when a platform admin is browsing every branch at once.
        public bool IsPlatformScope { get; set; }
    }

    public class UpdatePermissionsViewModel
    {
        [Required]
        public string UserId { get; set; } = string.Empty;

        // Permission codes as used by _RoleAssignmentModal.cshtml checkbox values.
        public List<string> Permissions { get; set; } = new();

        // Codes explicitly switched off for this user. These are stored as denials so a
        // manager can revoke a permission that the user's role grants by default.
        public List<string> RevokedPermissions { get; set; } = new();
    }

    public class StaffPermissionsViewModel
    {
        public string UserId { get; set; } = string.Empty;
        public List<string> Permissions { get; set; } = new();
        public bool IsMediPlusActive { get; set; }
    }
}
