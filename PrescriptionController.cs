using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using MediGuard.Data;
using MediGuard.Extensions;
using MediGuard.Filters;
using MediGuard.Models;
using MediGuard.Models.ViewModels;
using MediGuard.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace MediGuard.Controllers
{
    [Authorize]
    public class PrescriptionController : Controller
    {
        private readonly IPrescriptionService _prescriptionService;
        private readonly IFileStorageService _fileStorageService;
        private readonly LocalStorageService _localFiles;
        private readonly ApplicationDbContext _context;
        private readonly IConfiguration _configuration;
        private readonly ILogger<PrescriptionController> _logger;

        public PrescriptionController(
            IPrescriptionService prescriptionService,
            IFileStorageService fileStorageService,
            LocalStorageService localFiles,
            ApplicationDbContext context,
            IConfiguration configuration,
            ILogger<PrescriptionController> logger)
        {
            _prescriptionService = prescriptionService;
            _fileStorageService = fileStorageService;
            _localFiles = localFiles;
            _context = context;
            _configuration = configuration;
            _logger = logger;
        }

        private Guid GetCurrentPharmacyId() => this.ResolvePharmacyId();

        // ==========================================
        // Customer Prescription Upload Views (Ticket 33)
        // ==========================================

        [HttpGet]
        public async Task<IActionResult> Upload(Guid orderId)
        {
            // The upload form is always scoped to one order, so a bare /Prescription/Upload
            // link has nothing to attach the file to. Send those visitors to the list, which
            // links every order still waiting for a prescription copy.
            if (orderId == Guid.Empty)
            {
                return RedirectToAction(nameof(MyPrescriptions));
            }

            var order = await LoadAccessibleOrderAsync(orderId);
            if (order == null)
            {
                return NotFound("Order not found.");
            }

            var viewModel = new PrescriptionUploadViewModel
            {
                OrderId = orderId,
                OrderNumber = order.OrderNumber
            };

            return View(viewModel);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Upload(PrescriptionUploadViewModel model)
        {
            var order = await LoadAccessibleOrderAsync(model.OrderId);
            if (order == null)
            {
                return NotFound("Order not found.");
            }

            if (!ModelState.IsValid || model.PrescriptionFile == null)
            {
                model.OrderNumber = order.OrderNumber;
                return View(model);
            }

            try
            {
                // UploadPrescriptionAsync returns the relative file path string (Ticket 38)
                string filePath = await _fileStorageService.UploadPrescriptionAsync(
                    model.PrescriptionFile,
                    order.PharmacyId,
                    order.Id,
                    order.CustomerId ?? order.UserId,
                    model.Notes);

                if (string.IsNullOrEmpty(filePath))
                {
                    ModelState.AddModelError("PrescriptionFile", "Failed to upload prescription. Please try again.");
                    model.OrderNumber = order.OrderNumber;
                    return View(model);
                }

                TempData["SuccessMessage"] = "Prescription uploaded successfully. A pharmacist will review your order.";
                return RedirectToAction("Details", "Order", new { id = model.OrderId });
            }
            catch (Exception ex)
            {
                ModelState.AddModelError("PrescriptionFile", ex.Message ?? "An error occurred while uploading your prescription.");
                model.OrderNumber = order.OrderNumber;
                return View(model);
            }
        }

        // GET: /Prescription/MyPrescriptions - the customer's own uploads and review status
        [HttpGet]
        public async Task<IActionResult> MyPrescriptions()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
            {
                return Challenge();
            }

            var rows = await _context.Prescriptions
                .AsNoTracking()
                .Include(p => p.Order)
                .Where(p => p.CustomerId == userId
                            || (p.Order != null && (p.Order.CustomerId == userId || p.Order.UserId == userId)))
                .OrderByDescending(p => p.CreatedAt)
                .Take(100)
                .ToListAsync();

            var items = rows.Select(p => new MyPrescriptionItemViewModel
            {
                PrescriptionId = p.Id,
                OrderId = p.OrderId,
                OrderNumber = p.Order?.OrderNumber ?? p.OrderId.ToString(),
                Status = p.Status,
                UploadedText = OrderPresentation.Stamp(p.CreatedAt),
                ReviewedText = p.VerifiedAt == null ? null : OrderPresentation.Stamp(p.VerifiedAt.Value),
                PharmacistNote = string.Equals(p.Status, "REJECTED", StringComparison.OrdinalIgnoreCase)
                    ? (p.RejectionReason ?? p.Notes)
                    : p.Notes,
                CustomerNote = p.CustomerNote,
                FileUrl = ResolveDocumentUrl(p.FilePath, p.Id),
                FileType = p.FileType,
            }).ToList();

            var submittedOrderIds = rows.Select(p => p.OrderId).ToHashSet();

            var awaitingUpload = await _context.Orders
                .AsNoTracking()
                .Include(o => o.OrderItems).ThenInclude(i => i.Medicine)
                .Include(o => o.Pharmacy)
                .Where(o => (o.CustomerId == userId || o.UserId == userId)
                            && o.OrderStatus == OrderStatuses.PendingApproval)
                .OrderByDescending(o => o.CreatedAt)
                .Take(20)
                .ToListAsync();

            var pending = awaitingUpload
                .Where(o => !submittedOrderIds.Contains(o.Id)
                            && o.OrderItems.Any(i => i.Medicine?.RequiresPrescription == true))
                .Select(o => new AwaitingPrescriptionOrderViewModel
                {
                    OrderId = o.Id,
                    OrderNumber = o.OrderNumber,
                    PharmacyName = o.Pharmacy?.Name ?? "the pharmacy",
                    PlacedText = OrderPresentation.TimeAgo(o.CreatedAt),
                })
                .ToList();

            return View(new MyPrescriptionsViewModel { Items = items, AwaitingUpload = pending });
        }

        /// <summary>Serves a prescription copy that is stored on this server, after checking who is asking.</summary>
        [HttpGet]
        public async Task<IActionResult> Document(Guid id)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
            {
                return Challenge();
            }

            var prescription = await _context.Prescriptions
                .AsNoTracking()
                .Include(p => p.Order)
                .FirstOrDefaultAsync(p => p.Id == id);

            if (prescription == null)
            {
                return NotFound("Prescription not found.");
            }

            var ownerId = prescription.CustomerId ?? prescription.Order?.CustomerId ?? prescription.Order?.UserId;
            var isOwner = string.Equals(ownerId, userId, StringComparison.Ordinal);
            var branchPharmacyId = GetCurrentPharmacyId();
            var isBranchStaff = branchPharmacyId != Guid.Empty && prescription.PharmacyId == branchPharmacyId;

            if (!isOwner && !isBranchStaff)
            {
                return Forbid();
            }

            var fullPath = _localFiles.OpenRead(prescription.FilePath);
            if (fullPath == null)
            {
                return NotFound("The stored copy is no longer available.");
            }

            var contentType = Path.GetExtension(fullPath).ToLowerInvariant() switch
            {
                ".pdf" => "application/pdf",
                ".png" => "image/png",
                ".jpg" or ".jpeg" => "image/jpeg",
                _ => "application/octet-stream",
            };

            Response.Headers["Cache-Control"] = "private, max-age=300";
            return PhysicalFile(fullPath, contentType);
        }

        /// <summary>Loads an order the signed-in customer owns, or that belongs to the staff member's branch.</summary>
        private async Task<Order?> LoadAccessibleOrderAsync(Guid orderId)
        {
            if (orderId == Guid.Empty)
            {
                return null;
            }

            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var order = await _context.Orders
                .AsNoTracking()
                .FirstOrDefaultAsync(o => o.Id == orderId);

            if (order == null)
            {
                return null;
            }

            var ownsOrder = !string.IsNullOrEmpty(userId)
                && (order.CustomerId == userId || order.UserId == userId);
            var branchPharmacyId = GetCurrentPharmacyId();
            var staffOfBranch = branchPharmacyId != Guid.Empty && order.PharmacyId == branchPharmacyId;

            return ownsOrder || staffOfBranch ? order : null;
        }

        // ==========================================
        // Pharmacist Prescription Review Queue
        // ==========================================

        [HttpGet]
        [HasPermission("prescription.verify")]
        public async Task<IActionResult> PendingQueue(string status = "PENDING")
        {
            var pharmacyId = GetCurrentPharmacyId();
            if (pharmacyId == Guid.Empty)
            {
                TempData["ErrorMessage"] = "No pharmacy branch is linked to your account.";
                return RedirectToAction("Index", "Dashboard");
            }

            var requested = (status ?? "PENDING").Trim().ToUpperInvariant();
            var showAll = requested == "ALL";

            var query = _context.Prescriptions
                .AsNoTracking()
                .Where(p => p.PharmacyId == pharmacyId);

            if (!showAll)
            {
                query = query.Where(p => p.Status == requested);
            }

            var rows = await query
                .OrderByDescending(p => p.CreatedAt)
                .Take(200)
                .Select(p => new PrescriptionQueueItemViewModel
                {
                    PrescriptionId = p.Id,
                    OrderId = p.OrderId,
                    OrderNumber = p.Order != null ? p.Order.OrderNumber : string.Empty,
                    Status = p.Status,
                    FileType = p.FileType,
                    UploadedAt = p.CreatedAt,
                    CustomerName = p.Order != null && p.Order.Customer != null
                        ? p.Order.Customer.FullName
                        : "Walk-in / Guest Customer",
                    CustomerPhone = p.Order != null && p.Order.Customer != null
                        ? (p.Order.Customer.PhoneNumber ?? string.Empty)
                        : string.Empty,
                    OrderStatus = p.Order != null ? (p.Order.OrderStatus ?? p.Order.Status) : string.Empty,
                    TotalAmount = p.Order != null ? p.Order.TotalAmount : 0m,
                    ItemCount = p.Order != null ? p.Order.OrderItems.Count : 0,
                    RejectionReason = p.RejectionReason
                })
                .ToListAsync();

            await AttachMedicineSummaryAsync(rows);

            var counts = await _context.Prescriptions
                .AsNoTracking()
                .Where(p => p.PharmacyId == pharmacyId)
                .GroupBy(p => p.Status)
                .Select(g => new { Status = g.Key, Count = g.Count() })
                .ToListAsync();

            return View(new PrescriptionQueueViewModel
            {
                StatusFilter = showAll ? "ALL" : requested,
                Items = rows,
                PendingCount = counts.Where(c => c.Status == "PENDING").Sum(c => c.Count),
                ApprovedCount = counts.Where(c => c.Status == "APPROVED").Sum(c => c.Count),
                RejectedCount = counts.Where(c => c.Status == "REJECTED").Sum(c => c.Count)
            });
        }

        private async Task AttachMedicineSummaryAsync(List<PrescriptionQueueItemViewModel> rows)
        {
            var orderIds = rows.Where(r => r.OrderId != Guid.Empty).Select(r => r.OrderId).Distinct().ToList();
            if (orderIds.Count == 0)
            {
                return;
            }

            var items = await _context.OrderItems
                .AsNoTracking()
                .Where(oi => orderIds.Contains(oi.OrderId))
                .Select(oi => new
                {
                    oi.OrderId,
                    Name = oi.Medicine != null ? oi.Medicine.BrandName : "Unknown medicine",
                    oi.Quantity
                })
                .ToListAsync();

            foreach (var row in rows)
            {
                var lines = items.Where(i => i.OrderId == row.OrderId).ToList();
                row.MedicineSummary = lines.Count == 0
                    ? "No line items"
                    : string.Join(", ", lines.Select(l => $"{l.Name} ×{l.Quantity}"));
            }
        }

        // ==========================================
        // Pharmacist Prescription Review View (Ticket 34)
        // ==========================================

        [HttpGet]
        [HasPermission("prescription.verify")]
        public async Task<IActionResult> Review(Guid id)
        {
            var pharmacyId = GetCurrentPharmacyId();

            var prescription = await _context.Prescriptions
                .Include(p => p.Verifier)
                .Include(p => p.Order)
                    .ThenInclude(o => o!.Customer)
                .Include(p => p.Order)
                    .ThenInclude(o => o!.OrderItems)
                        .ThenInclude(oi => oi.Medicine)
                .FirstOrDefaultAsync(p => p.Id == id && p.PharmacyId == pharmacyId);

            if (prescription == null || prescription.Order == null)
            {
                return NotFound("Prescription or linked order not found.");
            }

            var order = prescription.Order;
            var storedPath = prescription.FilePath ?? string.Empty;
            var isPdf = string.Equals(Path.GetExtension(storedPath), ".pdf", StringComparison.OrdinalIgnoreCase);

            var model = new PrescriptionReviewViewModel
            {
                PrescriptionId = prescription.Id,
                OrderId = prescription.OrderId,
                OrderNumber = order.OrderNumber,
                FilePath = storedPath,
                FileUrl = ResolveDocumentUrl(storedPath, prescription.Id),
                FileType = isPdf ? "pdf" : "image",
                Status = prescription.Status ?? "PENDING",
                RejectionReason = prescription.RejectionReason,
                PharmacistNotes = prescription.Notes,
                VerifiedByName = prescription.Verifier?.FullName ?? prescription.Verifier?.Email,
                VerifiedAt = prescription.VerifiedAt,
                OrderStatus = order.OrderStatus ?? order.Status,
                CustomerNotes = order.Notes,
                PrescriptionCustomerNote = prescription.CustomerNote,
                UploadedAt = prescription.CreatedAt,
                CustomerId = order.Customer?.Id ?? order.CustomerId ?? string.Empty,
                CustomerName = order.Customer?.FullName ?? "Walk-in / Guest Customer",
                CustomerEmail = order.Customer?.Email ?? "N/A",
                CustomerPhone = order.Customer?.PhoneNumber ?? "N/A",
                TotalAmount = order.TotalAmount,
                Items = (order.OrderItems ?? Enumerable.Empty<OrderItem>()).Select(oi => new PrescriptionOrderItemViewModel
                {
                    BrandName = oi.Medicine?.BrandName ?? "Unknown Medicine",
                    GenericName = oi.Medicine?.GenericName ?? string.Empty,
                    Quantity = oi.Quantity,
                    UnitPrice = oi.UnitPrice,
                    RequiresPrescription = oi.Medicine?.RequiresPrescription ?? false
                }).ToList()
            };

            return View(model);
        }

        // ==========================================
        // Pharmacist Verification API Endpoints (Ticket 39)
        // ==========================================

        [HttpPost("Prescription/Approve")]
        [ValidateAntiForgeryToken]
        [HasPermission("prescription.verify")]
        public async Task<IActionResult> Approve([FromBody] ApprovePrescriptionRequest request)
        {
            if (request == null || request.PrescriptionId == Guid.Empty)
            {
                return BadRequest(new { success = false, message = "A valid PrescriptionId is required." });
            }

            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
            {
                return Unauthorized(new { success = false, message = "User identity could not be resolved." });
            }

            var (found, status) = await GetOwnedPrescriptionStatusAsync(request.PrescriptionId);
            if (!found)
            {
                return NotFound(new { success = false, message = "Prescription not found." });
            }
            if (IsDecided(status))
            {
                return Conflict(new { success = false, message = $"This prescription has already been {status!.ToLowerInvariant()}." });
            }

            try
            {
                await _prescriptionService.ApprovePrescriptionAsync(request.PrescriptionId, userId, request.Note);
                return Ok(new { success = true, message = "Prescription approved successfully." });
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { success = false, message = ex.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to approve prescription {PrescriptionId}", request.PrescriptionId);
                return StatusCode(500, new { success = false, message = "Unable to approve the prescription right now. Please try again." });
            }
        }

        [HttpPost("Prescription/Reject")]
        [ValidateAntiForgeryToken]
        [HasPermission("prescription.verify")]
        public async Task<IActionResult> Reject([FromBody] RejectPrescriptionRequest request)
        {
            if (request == null || request.PrescriptionId == Guid.Empty)
            {
                return BadRequest(new { success = false, message = "A valid PrescriptionId is required." });
            }

            if (string.IsNullOrWhiteSpace(request.Reason))
            {
                return BadRequest(new { success = false, message = "A non-empty rejection reason is required." });
            }

            var (found, status) = await GetOwnedPrescriptionStatusAsync(request.PrescriptionId);
            if (!found)
            {
                return NotFound(new { success = false, message = "Prescription not found." });
            }
            if (IsDecided(status))
            {
                return Conflict(new { success = false, message = $"This prescription has already been {status!.ToLowerInvariant()}." });
            }

            try
            {
                await _prescriptionService.RejectPrescriptionAsync(
                    request.PrescriptionId, request.Reason.Trim(), request.Note, User.FindFirstValue(ClaimTypes.NameIdentifier));
                return Ok(new { success = true, message = "Prescription rejected successfully." });
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { success = false, message = ex.Message });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { success = false, message = ex.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to reject prescription {PrescriptionId}", request.PrescriptionId);
                return StatusCode(500, new { success = false, message = "Unable to reject the prescription right now. Please try again." });
            }
        }

        // ==========================================
        // Helpers
        // ==========================================

        // Tenant check: only prescriptions of the current pharmacy are visible
        private async Task<(bool Found, string? Status)> GetOwnedPrescriptionStatusAsync(Guid prescriptionId)
        {
            var pharmacyId = GetCurrentPharmacyId();

            var row = await _context.Prescriptions
                .AsNoTracking()
                .Where(p => p.Id == prescriptionId && p.PharmacyId == pharmacyId)
                .Select(p => new { p.Status })
                .FirstOrDefaultAsync();

            return (row != null, row?.Status);
        }

        private static bool IsDecided(string? status) =>
            string.Equals(status, "APPROVED", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(status, "REJECTED", StringComparison.OrdinalIgnoreCase);

        // Turns the stored file path into a URL the browser can load.
        private string? ResolveDocumentUrl(string? storedPath, Guid prescriptionId)
        {
            return PrescriptionDocumentLink.Resolve(
                storedPath,
                prescriptionId,
                _configuration["Supabase:Url"],
                _configuration["Supabase:BucketName"]
                    ?? _configuration["Supabase:PrescriptionBucket"]
                    ?? _configuration["Supabase:Bucket"]);
        }
    }

    public class ApprovePrescriptionRequest
    {
        public Guid PrescriptionId { get; set; }
        public string? Note { get; set; }
    }

    public class RejectPrescriptionRequest
    {
        public Guid PrescriptionId { get; set; }
        public string Reason { get; set; } = string.Empty;
        public string? Note { get; set; }
    }
}