using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MediGuard.Data;
using MediGuard.Models;
using MediGuard.Models.ViewModels;
using MediGuard.Services;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;

namespace MediGuard.Controllers
{
    public class AccountController : Controller
    {
        private readonly IAuthService _authService;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly ApplicationDbContext _context;
        private readonly IProfilePhotoStore _photoStore;

        public AccountController(
            IAuthService authService,
            UserManager<ApplicationUser> userManager,
            SignInManager<ApplicationUser> signInManager,
            ApplicationDbContext context,
            IProfilePhotoStore photoStore)
        {
            _authService = authService;
            _userManager = userManager;
            _signInManager = signInManager;
            _context = context;
            _photoStore = photoStore;
        }

        // GET: /Account/Register
        [HttpGet]
        [AllowAnonymous]
        public IActionResult Register()
        {
            return View(new RegisterViewModel());
        }

        // POST: /Account/Register
        [HttpPost]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Register(RegisterViewModel model)
        {
            var canonicalRole = ApplicationRoles.Normalize(model.Role);
            if (!ApplicationRoles.IsAny(canonicalRole, ApplicationRoles.Customer, ApplicationRoles.Deliveryman))
            {
                ModelState.AddModelError(nameof(model.Role), "Choose Customer or Delivery. Pharmacy managers must use pharmacy registration.");
            }

            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var email = model.Email.Trim().ToLowerInvariant();
            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                FullName = model.FullName.Trim(),
                PhoneNumber = string.IsNullOrWhiteSpace(model.PhoneNumber) ? null : model.PhoneNumber.Trim(),
                Role = canonicalRole!,
                IsActive = true
            };

            var createResult = await _userManager.CreateAsync(user, model.Password);
            if (!createResult.Succeeded)
            {
                foreach (var error in createResult.Errors)
                {
                    ModelState.AddModelError(string.Empty, error.Description);
                }

                return View(model);
            }

            var roleResult = await _userManager.AddToRoleAsync(user, canonicalRole!);
            if (!roleResult.Succeeded)
            {
                await _userManager.DeleteAsync(user);
                foreach (var error in roleResult.Errors)
                {
                    ModelState.AddModelError(string.Empty, error.Description);
                }

                return View(model);
            }

            await _signInManager.SignInAsync(user, isPersistent: false);
            return RedirectToRoleDashboard(canonicalRole);
        }

        // GET: /Account/RegisterPharmacy
        [HttpGet("/Account/RegisterPharmacy")]
        [HttpGet("/Pharmacy/Register")]
        [AllowAnonymous]
        public IActionResult RegisterPharmacy()
        {
            return View(new RegisterPharmacyViewModel());
        }

        // POST: /Account/RegisterPharmacy
        [HttpPost("/Account/RegisterPharmacy")]
        [HttpPost("/Pharmacy/Register")]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RegisterPharmacy(RegisterPharmacyViewModel model)
        {
            var domainValidation = _authService.ValidateManagerEmailDomain(model.ManagerEmail, model.PharmacyDomain);
            if (!domainValidation.IsValid)
            {
                ModelState.AddModelError(nameof(model.ManagerEmail), domainValidation.ErrorMessage!);
            }

            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var (isSuccess, errorMessage) = await _authService.RegisterPharmacyWithManagerAsync(model);

            if (!isSuccess)
            {
                ModelState.AddModelError(string.Empty, errorMessage ?? "Registration failed.");
                return View(model);
            }

            // The manager account is created inactive, so it cannot log in yet. Send the
            // applicant to a static acknowledgement rather than the login screen.
            return RedirectToAction(nameof(ManagerPendingApproval));
        }

        // ==========================================
        // Hidden acting-admin registration (Ticket: approval workflow)
        // Unlisted: no header/footer/sidebar/menu links point here by design.
        // ==========================================

        // GET: /Account/RegisterSecretAdmin
        [HttpGet("/Account/RegisterSecretAdmin")]
        [AllowAnonymous]
        public IActionResult RegisterSecretAdmin()
        {
            return View(new SecretAdminRegisterViewModel());
        }

        // POST: /Account/RegisterSecretAdmin
        [HttpPost("/Account/RegisterSecretAdmin")]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RegisterSecretAdmin(SecretAdminRegisterViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var email = model.Email.Trim().ToLowerInvariant();
            if (await _userManager.FindByEmailAsync(email) != null)
            {
                ModelState.AddModelError(string.Empty, "An account with this email already exists.");
                return View(model);
            }

            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                FullName = model.FullName.Trim(),
                PhoneNumber = string.IsNullOrWhiteSpace(model.PhoneNumber) ? null : model.PhoneNumber.Trim(),
                Role = ApplicationRoles.Admin,
                // Inactive until a Top Admin flips IsActive = true directly in PostgreSQL.
                IsActive = false,
                EmailConfirmed = true,
                CreatedAt = DateTime.UtcNow
            };

            var createResult = await _userManager.CreateAsync(user, model.Password);
            if (!createResult.Succeeded)
            {
                foreach (var error in createResult.Errors)
                {
                    ModelState.AddModelError(string.Empty, error.Description);
                }

                return View(model);
            }

            await _userManager.AddToRoleAsync(user, ApplicationRoles.Admin);

            // No sign-in here: the account is inactive and the login guard blocks it
            // until a Top Admin activates the row directly in the database.
            return RedirectToAction(nameof(AdminPendingActivation));
        }

        // GET: /Account/AdminPendingActivation
        [HttpGet("/Account/AdminPendingActivation")]
        [AllowAnonymous]
        public IActionResult AdminPendingActivation()
        {
            return View();
        }

        // GET: /Account/ManagerPendingApproval
        [HttpGet("/Account/ManagerPendingApproval")]
        [AllowAnonymous]
        public IActionResult ManagerPendingApproval()
        {
            return View();
        }

        // GET: /Account/Login
        [HttpGet]
        [AllowAnonymous]
        public IActionResult Login(string? returnUrl = null)
        {
            ViewData["ReturnUrl"] = returnUrl;
            return View(new LoginViewModel());
        }

        // POST: /Account/Login
        [HttpPost]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(LoginViewModel model, string? returnUrl = null)
        {
            ViewData["ReturnUrl"] = returnUrl;

            if (!ModelState.IsValid)
            {
                return View(model);
            }

            // Account-state guard: runs before either authentication path so inactive
            // (pending-approval or not-yet-activated) accounts can never sign in, including
            // through the Identity PasswordSignInAsync fallback which ignores IsActive.
            var account = await _userManager.FindByEmailAsync(model.Email!);
            if (account != null && !account.IsActive)
            {
                ModelState.AddModelError(string.Empty, "Your account is pending administrator approval and activation.");
                return View(model);
            }

            // Server-Side Guard on Login: Manager Email Domain Check
            if (ApplicationRoles.Is(model.Role, ApplicationRoles.PharmacyManager))
            {
                var forbiddenDomains = new[] { "gmail.com", "yahoo.com", "hotmail.com", "outlook.com", "icloud.com" };
                var domain = model.Email?.Split('@').LastOrDefault()?.ToLower();

                if (domain != null && forbiddenDomains.Contains(domain))
                {
                    ModelState.AddModelError("Email", "Managers must use an official pharmacy domain email (e.g., manager@citypharmacy.com).");
                    return View(model);
                }
            }

            // 1. Try AuthService custom authentication (for custom cookie scheme)
            var (isSuccess, errorMessage, principal) = await _authService.AuthenticateUserAsync(model.Email!, model.Password);

            if (isSuccess && principal != null)
            {
                var authProperties = new AuthenticationProperties
                {
                    IsPersistent = model.RememberMe,
                    ExpiresUtc = DateTimeOffset.UtcNow.AddHours(8),
                    AllowRefresh = true
                };

                await HttpContext.SignInAsync(
                    IdentityConstants.ApplicationScheme,
                    principal,
                    authProperties);

                if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                {
                    return Redirect(returnUrl);
                }

                return RedirectToRoleDashboard(principal);
            }

            // 2. Fallback to ASP.NET Core Identity SignInManager
            var signInResult = await _signInManager.PasswordSignInAsync(
                model.Email!,
                model.Password,
                model.RememberMe,
                lockoutOnFailure: false);

            if (signInResult.Succeeded)
            {
                if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                {
                    return Redirect(returnUrl);
                }

                var signedInUser = await _userManager.FindByEmailAsync(model.Email!);
                var roles = signedInUser is null
                    ? Array.Empty<string>()
                    : await _userManager.GetRolesAsync(signedInUser);

                return RedirectToRoleDashboard(roles.FirstOrDefault() ?? signedInUser?.Role);
            }

            ModelState.AddModelError(string.Empty, errorMessage ?? "Invalid login attempt.");
            return View(model);
        }

        /// <summary>
        /// Sends each role to its own landing surface. Branch staff and admins get the
        /// operational dashboard; customers go straight to the storefront they order from.
        /// </summary>
        private IActionResult RedirectToRoleDashboard(string? role)
        {
            var canonical = ApplicationRoles.Normalize(role) ?? ApplicationRoles.Customer;

            return canonical switch
            {
                ApplicationRoles.Deliveryman => RedirectToAction("Index", "Deliveryman"),
                ApplicationRoles.Customer => RedirectToAction("Index", "Storefront"),
                _ => RedirectToAction("Index", "Dashboard")
            };
        }

        private IActionResult RedirectToRoleDashboard(ClaimsPrincipal principal)
        {
            var role = principal.FindAll(ClaimTypes.Role)
                .Select(c => c.Value)
                .FirstOrDefault(v => ApplicationRoles.Normalize(v) != null);

            return RedirectToRoleDashboard(role);
        }

        // GET: /Account/UserProfile
        [HttpGet]
        [Authorize]
        public async Task<IActionResult> UserProfile()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return NotFound();
            }

            return View(await BuildProfileAsync(user));
        }

        // POST: /Account/UserProfile
        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UserProfile(UserProfileViewModel model)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return NotFound();
            }

            if (!ModelState.IsValid)
            {
                // Email is read-only on this form, so it can never fail it. Drop the entry
                // instead of blocking the save with a field the user cannot edit anyway.
                ModelState.Remove(nameof(model.Email));
            }

            if (!ModelState.IsValid)
            {
                model.ProfilePhotoUrl = user.ProfilePhotoUrl;
                return View(model);
            }

            string? replacedPhotoUrl = null;
            string? nextPhotoUrl = user.ProfilePhotoUrl;
            bool photoUploaded = false;

            if (model.PhotoFile != null)
            {
                try
                {
                    nextPhotoUrl = await _photoStore.UploadAsync(model.PhotoFile, user.Id);
                    replacedPhotoUrl = user.ProfilePhotoUrl;
                    photoUploaded = true;
                }
                catch (ArgumentException ex)
                {
                    ModelState.AddModelError("PhotoFile", ex.Message);
                    model.ProfilePhotoUrl = user.ProfilePhotoUrl;
                    return View(model);
                }
            }
            else if (model.RemovePhoto && !string.IsNullOrWhiteSpace(user.ProfilePhotoUrl))
            {
                replacedPhotoUrl = user.ProfilePhotoUrl;
                nextPhotoUrl = null;
            }

            user.FullName = model.FullName.Trim();
            user.PhoneNumber = string.IsNullOrWhiteSpace(model.PhoneNumber) ? null : model.PhoneNumber.Trim();
            user.PersonalInfoNote = string.IsNullOrWhiteSpace(model.PersonalInfoNote) ? null : model.PersonalInfoNote.Trim();
            user.ProfilePhotoUrl = nextPhotoUrl;

            var result = await _userManager.UpdateAsync(user);
            if (!result.Succeeded)
            {
                // The record kept its old picture, so drop the file we just wrote.
                if (photoUploaded)
                {
                    await _photoStore.DeleteAsync(nextPhotoUrl);
                }

                if (photoUploaded || model.RemovePhoto)
                {
                    user.ProfilePhotoUrl = replacedPhotoUrl;
                }

                foreach (var error in result.Errors)
                {
                    ModelState.AddModelError(string.Empty, error.Description);
                }

                model.ProfilePhotoUrl = user.ProfilePhotoUrl;
                return View(model);
            }

            await _photoStore.DeleteAsync(replacedPhotoUrl);

            TempData["SuccessMessage"] = model.PhotoFile != null
                ? "Profile updated, including your photo."
                : "Profile updated.";
            return RedirectToAction(nameof(UserProfile));
        }

        private async Task<UserProfileViewModel> BuildProfileAsync(ApplicationUser user)
        {
            var roles = await _userManager.GetRolesAsync(user);
            var canonical = ApplicationRoles.Normalize(user.Role) ?? roles.FirstOrDefault() ?? user.Role;

            var pharmacyName = user.PharmacyId.HasValue
                ? await _context.Pharmacies
                    .Where(p => p.Id == user.PharmacyId.Value)
                    .Select(p => p.Name)
                    .FirstOrDefaultAsync()
                : null;

            return new UserProfileViewModel
            {
                UserId = user.Id,
                Email = user.Email ?? string.Empty,
                FullName = user.FullName,
                PhoneNumber = user.PhoneNumber,
                PersonalInfoNote = user.PersonalInfoNote,
                ProfilePhotoUrl = user.ProfilePhotoUrl,
                Role = canonical,
                PharmacyName = pharmacyName,
                IsActive = user.IsActive,
                CreatedAt = user.CreatedAt
            };
        }

        // GET: /Account/AccessDenied
        [HttpGet]
        [AllowAnonymous]
        public IActionResult AccessDenied()
        {
            return View();
        }

        // POST: /Account/Logout
        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
            return RedirectToAction("Index", "Home");
        }
    }
}