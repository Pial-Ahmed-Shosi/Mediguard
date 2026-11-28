using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;

namespace MediGuard.Models.ViewModels
{
    public class UserProfileViewModel
    {
        public string UserId { get; set; } = string.Empty;

        [EmailAddress]
        public string Email { get; set; } = string.Empty;

        [Required(ErrorMessage = "Full name is required.")]
        [StringLength(150, ErrorMessage = "Full name cannot exceed 150 characters.")]
        [Display(Name = "Full name")]
        public string FullName { get; set; } = string.Empty;

        [Phone(ErrorMessage = "Enter a valid phone number.")]
        [Display(Name = "Phone number")]
        public string? PhoneNumber { get; set; }

        [Display(Name = "Notes visible to your branch")]
        [StringLength(500, ErrorMessage = "Notes cannot exceed 500 characters.")]
        public string? PersonalInfoNote { get; set; }

        /// <summary>URL already stored for the account, e.g. /Files/avatars/xyz.jpg</summary>
        public string? ProfilePhotoUrl { get; set; }

        [Display(Name = "Profile photo")]
        public IFormFile? PhotoFile { get; set; }

        [Display(Name = "Remove my current photo")]
        public bool RemovePhoto { get; set; }

        [Display(Name = "Role")]
        public string Role { get; set; } = string.Empty;

        [Display(Name = "Pharmacy")]
        public string? PharmacyName { get; set; }

        [Display(Name = "Account status")]
        public bool IsActive { get; set; }

        [Display(Name = "Member since")]
        public System.DateTime CreatedAt { get; set; }
    }
}
