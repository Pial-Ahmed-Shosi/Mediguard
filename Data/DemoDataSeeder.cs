using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MediGuard.Models;

namespace MediGuard.Data
{
    /// <summary>
    /// Development-only fixture data: one branch, one account per role, and a small
    /// catalog so every dashboard has something real to render. Idempotent, and never
    /// invoked outside the Development environment.
    /// </summary>
    public static class DemoDataSeeder
    {
        public const string DemoPassword = "Mediguard123";

        private sealed record DemoAccount(string Email, string FullName, string Role, bool BranchScoped);

        private static readonly DemoAccount[] Accounts =
        {
            new("admin@mediguard.app",      "Platform Administrator", ApplicationRoles.Admin,          false),
            new("manager@citypharmacy.app", "Rafiq Rahman",           ApplicationRoles.PharmacyManager, true),
            new("pharmacist@citypharmacy.app", "Nabila Karim",        ApplicationRoles.Pharmacist,     true),
            new("cashier@citypharmacy.app", "Sabbir Hossain",        ApplicationRoles.Cashier,        true),
            new("rider@citypharmacy.app",   "Jubayer Ahmed",         ApplicationRoles.Deliveryman,    true),
            new("customer@example.com",     "Tanjila Akter",         ApplicationRoles.Customer,       false),
        };

        public static async Task SeedAsync(
            ApplicationDbContext context,
            UserManager<ApplicationUser> userManager,
            ILogger logger)
        {
            var pharmacy = await EnsurePharmacyAsync(context);
            var users = await EnsureUsersAsync(context, userManager, pharmacy, logger);

            var (categories, manufacturers) = await EnsureCatalogAsync(context, pharmacy);
            var medicines = await EnsureMedicinesAsync(context, pharmacy, categories, manufacturers);
            await EnsureBatchesAsync(context, pharmacy.Id, medicines);
            await context.SaveChangesAsync();

            await EnsureStorefrontAsync(context, pharmacy.Id, categories, medicines);
            await EnsureOrderFlowAsync(context, pharmacy.Id, users, medicines);
            await EnsurePrescriptionQueueAsync(context, pharmacy.Id, users, medicines);
            await EnsureRiderDispatchesAsync(context, pharmacy.Id, users);

            await context.SaveChangesAsync();
            logger.LogInformation("Demo data ready. Sign in with any role account, password {Password}.", DemoPassword);
        }

        private static async Task<Pharmacy> EnsurePharmacyAsync(ApplicationDbContext context)
        {
            const string domain = "citypharmacy.app";
            var existing = await context.Pharmacies.FirstOrDefaultAsync(p => p.Domain == domain);
            if (existing != null)
            {
                return existing;
            }

            var pharmacy = new Pharmacy
            {
                Name = "City Pharmacy",
                LicenseNumber = "DHAKA-LIC-2026-0041",
                Domain = domain,
                Address = "House 12, Road 5, Dhanmondi",
                City = "Dhaka",
                IsMediPlusActive = true,
                MediPlusExpiresAt = DateTime.UtcNow.AddMonths(6)
            };
            context.Pharmacies.Add(pharmacy);
            return pharmacy;
        }

        private static async Task<Dictionary<string, ApplicationUser>> EnsureUsersAsync(
            ApplicationDbContext context,
            UserManager<ApplicationUser> userManager,
            Pharmacy pharmacy,
            ILogger logger)
        {
            var byEmail = new Dictionary<string, ApplicationUser>(StringComparer.OrdinalIgnoreCase);

            foreach (var account in Accounts)
            {
                var user = await userManager.FindByEmailAsync(account.Email);
                if (user == null)
                {
                    user = new ApplicationUser
                    {
                        UserName = account.Email,
                        Email = account.Email,
                        EmailConfirmed = true,
                        PhoneNumber = "01712345678",
                        PhoneNumberConfirmed = true,
                        FullName = account.FullName,
                        Role = account.Role,
                        IsActive = true,
                        PharmacyId = account.BranchScoped ? pharmacy.Id : null,
                        PersonalInfoNote = "Demo account created by the development seeder."
                    };

                    var created = await userManager.CreateAsync(user, DemoPassword);
                    if (!created.Succeeded)
                    {
                        logger.LogWarning("Demo account {Email} not created: {Errors}",
                            account.Email, string.Join("; ", created.Errors.Select(e => e.Description)));
                        continue;
                    }

                    await userManager.AddToRoleAsync(user, account.Role);
                    logger.LogInformation("Created demo account {Email} as {Role}", account.Email, account.Role);
                }
                else if (user.PharmacyId != (account.BranchScoped ? pharmacy.Id : null))
                {
                    user.PharmacyId = account.BranchScoped ? pharmacy.Id : null;
                    await context.SaveChangesAsync();
                }

                byEmail[account.Email] = user;
            }

            return byEmail;
        }

        private static async Task<(List<Category> Categories, List<Manufacturer> Manufacturers)> EnsureCatalogAsync(
            ApplicationDbContext context, Pharmacy pharmacy)
        {
            var categories = await context.Categories
                .Where(c => c.PharmacyId == pharmacy.Id)
                .OrderBy(c => c.Name)
                .ToListAsync();

            if (categories.Count == 0)
            {
                string[] names = { "Analgesic", "Antibiotic", "Antacid", "Vitamin & Supplement", "Cardiovascular" };
                categories = names.Select(n => new Category
                {
                    PharmacyId = pharmacy.Id,
                    Name = n,
                    Description = $"{n} products"
                }).ToList();
                context.Categories.AddRange(categories);
            }

            var manufacturers = await context.Manufacturers
                .Where(m => m.PharmacyId == pharmacy.Id)
                .OrderBy(m => m.Name)
                .ToListAsync();

            if (manufacturers.Count == 0)
            {
                string[] names = { "Square Pharmaceuticals", "Beximco Pharmaceuticals", "ACI Limited" };
                manufacturers = names.Select(n => new Manufacturer
                {
                    PharmacyId = pharmacy.Id,
                    Name = n,
                    ContactEmail = "info@example-pharma.bd",
                    Phone = "02-55001234",
                    Address = "Dhaka, Bangladesh"
                }).ToList();
                context.Manufacturers.AddRange(manufacturers);
            }

            return (categories, manufacturers);
        }

        private sealed record DemoMedicine(string Brand, string Generic, decimal Price, bool Rx, string Category, string Unit);

        private static readonly DemoMedicine[] MedicineSpecs =
        {
            new("Napa Extra", "Paracetamol + Caffeine", 8.50m,  false, "Analgesic", "Tablet"),
            new("Flexi", "Aceclofenac", 12.00m,          false, "Analgesic", "Tablet"),
            new("Novidat", "Ciprofloxacin", 25.00m,       true,  "Antibiotic", "Tablet"),
            new("Amoxil", "Amoxicillin", 18.00m,          true,  "Antibiotic", "Capsule"),
            new("Kesiol", "Pantoprazole", 15.00m,         false, "Antacid", "Tablet"),
            new("Biomedal Syrup", "Paracetamol", 65.00m,  false, "Analgesic", "Bottle"),
            new("Reduvit", "Multivitamin", 120.00m,       false, "Vitamin & Supplement", "Tablet"),
            new("Norvasc", "Amlodipine", 30.00m,          true,  "Cardiovascular", "Tablet"),
        };

        private static async Task<List<Medicine>> EnsureMedicinesAsync(
            ApplicationDbContext context,
            Pharmacy pharmacy,
            List<Category> categories,
            List<Manufacturer> manufacturers)
        {
            var existing = await context.Medicines
                .Where(m => m.PharmacyId == pharmacy.Id)
                .ToListAsync();

            if (existing.Count > 0)
            {
                return existing.OrderBy(m => m.BrandName).ToList();
            }

            var medicines = new List<Medicine>();
            for (var i = 0; i < MedicineSpecs.Length; i++)
            {
                var spec = MedicineSpecs[i];
                var category = categories.FirstOrDefault(c =>
                    c.Name.Equals(spec.Category, StringComparison.OrdinalIgnoreCase));
                var manufacturer = manufacturers[i % manufacturers.Count];

                var medicine = new Medicine
                {
                    PharmacyId = pharmacy.Id,
                    CategoryId = category?.Id,
                    ManufacturerId = manufacturer.Id,
                    BrandName = spec.Brand,
                    GenericName = spec.Generic,
                    RequiresPrescription = spec.Rx,
                    Price = spec.Price,
                    Unit = spec.Unit,
                    Barcode = $"890{i:D7}",
                    IsActive = true
                };
                medicines.Add(medicine);
                context.Medicines.Add(medicine);
            }

            await context.SaveChangesAsync();
            return medicines;
        }

        private static async Task EnsureBatchesAsync(
            ApplicationDbContext context, Guid pharmacyId, List<Medicine> medicines)
        {
            var hasBatches = await context.Batches.AnyAsync(b => b.PharmacyId == pharmacyId);
            if (hasBatches)
            {
                return;
            }

            var today = DateTime.UtcNow.Date;
            for (var i = 0; i < medicines.Count; i++)
            {
                var medicine = medicines[i];

                // One healthy batch per medicine, plus deliberately thin/expiring stock
                // so the alert tiles and POS FEFO deduction have realistic data.
                var healthy = new Batch
                {
                    PharmacyId = pharmacyId,
                    MedicineId = medicine.Id,
                    BatchNumber = $"B-{medicine.BrandName[..Math.Min(4, medicine.BrandName.Length)].ToUpperInvariant()}-{i + 1:D2}",
                    Quantity = 400 + i * 25,
                    RemainingQuantity = 400 + i * 25,
                    PurchasePrice = medicine.Price * 0.7m,
                    SellingPrice = medicine.Price,
                    LowStockThreshold = 50,
                    ManufacturingDate = today.AddMonths(-10),
                    ExpiryDate = today.AddMonths(16),
                    Status = "ACTIVE"
                };

                context.Batches.Add(healthy);

                if (i % 3 == 0)
                {
                    context.Batches.Add(new Batch
                    {
                        PharmacyId = pharmacyId,
                        MedicineId = medicine.Id,
                        BatchNumber = $"{healthy.BatchNumber}-L",
                        Quantity = 12,
                        RemainingQuantity = 12,
                        PurchasePrice = medicine.Price * 0.7m,
                        SellingPrice = medicine.Price,
                        LowStockThreshold = 50,
                        ManufacturingDate = today.AddMonths(-20),
                        ExpiryDate = today.AddMonths(20),
                        Status = "ACTIVE"
                    });
                }

                if (i % 4 == 1)
                {
                    context.Batches.Add(new Batch
                    {
                        PharmacyId = pharmacyId,
                        MedicineId = medicine.Id,
                        BatchNumber = $"{healthy.BatchNumber}-E",
                        Quantity = 40,
                        RemainingQuantity = 40,
                        PurchasePrice = medicine.Price * 0.7m,
                        SellingPrice = medicine.Price,
                        LowStockThreshold = 50,
                        ManufacturingDate = today.AddMonths(-30),
                        ExpiryDate = today.AddDays(18),
                        Status = "ACTIVE"
                    });
                }
            }
        }

        private static async Task EnsureStorefrontAsync(
            ApplicationDbContext context,
            Guid pharmacyId,
            List<Category> categories,
            List<Medicine> medicines)
        {
            // Listings created before storefront rows were linked to the catalog are matched back by name.
            var unlinked = await context.StorefrontProducts
                .Where(s => s.PharmacyId == pharmacyId && s.MedicineId == null)
                .ToListAsync();

            foreach (var row in unlinked)
            {
                var match = medicines.FirstOrDefault(m =>
                    string.Equals(m.BrandName, row.BrandName, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(m.GenericName, row.GenericName, StringComparison.OrdinalIgnoreCase));

                if (match != null)
                {
                    row.MedicineId = match.Id;
                }
            }

            var hasProducts = await context.StorefrontProducts.AnyAsync(s => s.PharmacyId == pharmacyId);
            if (hasProducts)
            {
                return;
            }

            foreach (var medicine in medicines)
            {
                var stock = await context.Batches
                    .Where(b => b.MedicineId == medicine.Id && b.Status == "ACTIVE")
                    .SumAsync(b => (int?)b.Quantity) ?? 0;

                context.StorefrontProducts.Add(new StorefrontProduct
                {
                    PharmacyId = pharmacyId,
                    MedicineId = medicine.Id,
                    CategoryId = medicine.CategoryId
                        ?? categories.FirstOrDefault()?.Id,
                    BrandName = medicine.BrandName,
                    GenericName = medicine.GenericName,
                    UnitPrice = medicine.Price,
                    StockQuantity = stock,
                    RequiresPrescription = medicine.RequiresPrescription,
                    IsActive = true
                });
            }
        }

        /// <summary>
        /// An order can be handed to a rider (Order.DeliverymanId) without a matching row in the
        /// deliveries table, which makes it invisible on the rider portal. Backfill the missing
        /// dispatch so the rider queue always matches the assignment on the order.
        /// </summary>
        private static async Task EnsureRiderDispatchesAsync(
            ApplicationDbContext context,
            Guid pharmacyId,
            Dictionary<string, ApplicationUser> users)
        {
            if (!users.TryGetValue("rider@citypharmacy.app", out var rider))
            {
                return;
            }

            var openOrderStates = OrderStatuses.OpenStates.ToArray();

            var assignedOrders = await context.Orders
                .Where(o => o.PharmacyId == pharmacyId
                            && (o.DeliverymanId == rider.Id || o.AssignedDeliverymanId == rider.Id)
                            && (o.OrderStatus == null || openOrderStates.Contains(o.OrderStatus))
                            && !context.Deliveries.Any(d => d.OrderId == o.Id))
                .ToListAsync();

            if (assignedOrders.Count == 0)
            {
                return;
            }

            foreach (var order in assignedOrders)
            {
                var status = OrderDeliveryStatuses.Normalize(order.DeliveryStatus) switch
                {
                    OrderDeliveryStatuses.InTransit => DeliveryStatuses.InTransit,
                    OrderDeliveryStatuses.PickedUp => DeliveryStatuses.PickedUp,
                    _ => DeliveryStatuses.Assigned
                };

                context.Deliveries.Add(new Delivery
                {
                    PharmacyId = pharmacyId,
                    OrderId = order.Id,
                    DeliverymanId = rider.Id,
                    DeliveryType = order.IsB2BOrder ? "B2B" : "B2C",
                    Status = status,
                    DeliveryAddress = order.ShippingAddress,
                    AssignedAt = order.UpdatedAt ?? order.CreatedAt
                });
            }

            await context.SaveChangesAsync();
        }

        private static async Task EnsureOrderFlowAsync(
            ApplicationDbContext context,
            Guid pharmacyId,
            Dictionary<string, ApplicationUser> users,
            List<Medicine> medicines)
        {
            var hasOrders = await context.Orders.AnyAsync(o => o.PharmacyId == pharmacyId);
            if (hasOrders || medicines.Count == 0)
            {
                return;
            }

            if (!users.TryGetValue("customer@example.com", out var customer)
                || !users.TryGetValue("rider@citypharmacy.app", out var rider)
                || !users.TryGetValue("manager@citypharmacy.app", out var manager))
            {
                return;
            }

            var batches = await context.Batches
                .Where(b => b.PharmacyId == pharmacyId && b.Status == "ACTIVE")
                .OrderBy(b => b.ExpiryDate)
                .ToListAsync();

            var completed = BuildOrder(context, pharmacyId, customer, "MG-DEMO-1001",
                OrderStatuses.Completed, "PAID", "CASH",
                OrderDeliveryStatuses.NotRequired, daysAgo: 12, rider: null,
                lines: new[] { (medicines[0], batches, 6) });

            var readyForRider = BuildOrder(context, pharmacyId, customer, "MG-DEMO-1002",
                OrderStatuses.ReadyForPickup, "UNPAID", "COD",
                OrderDeliveryStatuses.Assigned, daysAgo: 0, rider: rider,
                lines: new[] { (medicines[4], batches, 10), (medicines[6], batches, 2) });

            BuildOrder(context, pharmacyId, customer, "MG-DEMO-1003",
                OrderStatuses.OutForDelivery, "UNPAID", "COD",
                OrderDeliveryStatuses.InTransit, daysAgo: 1, rider: rider,
                lines: new[] { (medicines[1], batches, 4) });

            if (readyForRider != null && rider != null)
            {
                context.Deliveries.Add(new Delivery
                {
                    PharmacyId = pharmacyId,
                    OrderId = readyForRider.Id,
                    DeliverymanId = rider.Id,
                    DeliveryType = "B2C",
                    Status = DeliveryStatuses.Assigned,
                    RecipientName = customer.FullName,
                    RecipientPhone = customer.PhoneNumber,
                    DeliveryAddress = "House 21, Road 8, Dhanmondi, Dhaka",
                    AssignedAt = DateTime.UtcNow.AddHours(-3)
                });
            }

            if (completed != null && medicines.Any(m => m.RequiresPrescription))
            {
                var rxMedicine = medicines.First(m => m.RequiresPrescription);
                context.Prescriptions.Add(new Prescription
                {
                    PharmacyId = pharmacyId,
                    OrderId = completed.Id,
                    CustomerId = customer.Id,
                    FilePath = "demo/prescription-sample.jpg",
                    FileType = "jpg",
                    Status = "PENDING",
                    Notes = "Awaiting pharmacist verification.",
                    CreatedAt = DateTime.UtcNow.AddHours(-6),
                    UpdatedAt = DateTime.UtcNow.AddHours(-6)
                });

                context.Prescriptions.Add(new Prescription
                {
                    PharmacyId = pharmacyId,
                    OrderId = completed?.Id ?? Guid.Empty,
                    CustomerId = customer.Id,
                    FilePath = "demo/prescription-approved.jpg",
                    FileType = "jpg",
                    Status = "APPROVED",
                    VerifiedById = manager.Id,
                    VerifiedAt = DateTime.UtcNow.AddDays(-3),
                    Notes = $"Verified against original copy for {rxMedicine.BrandName}.",
                    CreatedAt = DateTime.UtcNow.AddDays(-4),
                    UpdatedAt = DateTime.UtcNow.AddDays(-3)
                });
            }

            await context.SaveChangesAsync();
        }

        /// <summary>
        /// Rx orders that are still waiting on a pharmacist decision, so the review terminal
        /// has live work to approve or reject. Re-runs on every start and only fills gaps.
        /// </summary>
        private static async Task EnsurePrescriptionQueueAsync(
            ApplicationDbContext context,
            Guid pharmacyId,
            Dictionary<string, ApplicationUser> users,
            List<Medicine> medicines)
        {
            var rxMedicine = medicines.FirstOrDefault(m => m.RequiresPrescription);
            if (rxMedicine == null
                || !users.TryGetValue("customer@example.com", out var customer))
            {
                return;
            }

            var batches = await context.Batches
                .Where(b => b.PharmacyId == pharmacyId && b.Status == "ACTIVE")
                .OrderBy(b => b.ExpiryDate)
                .ToListAsync();

            var queue = new[]
            {
                ("MG-DEMO-2001", "/images/demo-prescription.svg", "Paper prescription photographed at home."),
                ("MG-DEMO-2002", "/images/demo-prescription.svg", "Prescription uploaded from the order page.")
            };

            foreach (var (orderNumber, filePath, customerNote) in queue)
            {
                if (await context.Orders.AnyAsync(o => o.OrderNumber == orderNumber))
                {
                    continue;
                }

                var order = BuildOrder(context, pharmacyId, customer, orderNumber,
                    OrderStatuses.PendingApproval, "UNPAID", "COD",
                    OrderDeliveryStatuses.NotRequired, daysAgo: 0, rider: null,
                    lines: new[] { (rxMedicine, batches, 2) });

                if (order == null)
                {
                    continue;
                }

                order.Notes = customerNote;

                context.Prescriptions.Add(new Prescription
                {
                    PharmacyId = pharmacyId,
                    OrderId = order.Id,
                    CustomerId = customer.Id,
                    FilePath = filePath,
                    FileType = "svg",
                    Status = "PENDING",
                    Notes = "Awaiting pharmacist verification.",
                    CreatedAt = DateTime.UtcNow.AddHours(-2),
                    UpdatedAt = DateTime.UtcNow.AddHours(-2)
                });
            }

            await context.SaveChangesAsync();
        }

        private static Order? BuildOrder(
            ApplicationDbContext context,
            Guid pharmacyId,
            ApplicationUser customer,
            string orderNumber,
            string orderStatus,
            string paymentStatus,
            string paymentMethod,
            string deliveryStatus,
            int daysAgo,
            ApplicationUser? rider,
            (Medicine Medicine, List<Batch> Batches, int Qty)[] lines)
        {
            var order = new Order
            {
                PharmacyId = pharmacyId,
                UserId = customer.Id,
                CustomerId = customer.Id,
                OrderNumber = orderNumber,
                OrderType = "B2C_ONLINE",
                PaymentStatus = paymentStatus,
                PaymentMethod = paymentMethod,
                Status = orderStatus,
                OrderStatus = orderStatus,
                DeliveryStatus = deliveryStatus,
                DeliverymanId = rider?.Id,
                AssignedDeliverymanId = rider?.Id,
                ShippingAddress = "House 21, Road 8, Dhanmondi, Dhaka",
                Notes = "Demo order created by the development seeder.",
                CreatedAt = DateTime.UtcNow.AddDays(-daysAgo),
                UpdatedAt = DateTime.UtcNow.AddDays(-daysAgo)
            };

            decimal subtotal = 0m;
            foreach (var (medicine, batches, qty) in lines)
            {
                var batch = batches.FirstOrDefault(b => b.MedicineId == medicine.Id
                                    && b.Quantity >= qty)
                            ?? batches.FirstOrDefault(b => b.MedicineId == medicine.Id);
                if (batch == null)
                {
                    continue;
                }

                var lineTotal = Math.Round(medicine.Price * qty, 2);
                subtotal += lineTotal;

                order.OrderItems.Add(new OrderItem
                {
                    MedicineId = medicine.Id,
                    BatchId = batch.Id,
                    Quantity = qty,
                    UnitPrice = medicine.Price,
                    TotalPrice = lineTotal,
                    LineTotal = lineTotal
                });
            }

            if (order.OrderItems.Count == 0)
            {
                return null;
            }

            order.Subtotal = subtotal;
            order.TotalAmount = subtotal;
            context.Orders.Add(order);
            return order;
        }
    }
}
