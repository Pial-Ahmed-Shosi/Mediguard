namespace MediGuard.Models
{
    /// <summary>
    /// Single source of truth for role names and permission codes.
    /// Historical code used several spellings for the same role, so callers should
    /// always compare against a value returned by Normalize() rather than a literal.
    /// </summary>
    public static class ApplicationRoles
    {
        public const string Admin = "Admin";
        public const string PharmacyManager = "Pharmacy Manager";
        public const string Pharmacist = "Pharmacist";
        public const string Cashier = "Cashier";
        public const string Deliveryman = "Deliveryman";
        public const string Customer = "Customer";

        public static readonly IReadOnlyList<string> All = new[]
        {
            Admin, PharmacyManager, Pharmacist, Cashier, Deliveryman, Customer
        };

        /// <summary>Roles that govern the platform rather than a single branch.</summary>
        public static readonly IReadOnlyList<string> PlatformRoles = new[] { Admin };

        /// <summary>Roles scoped to one pharmacy branch.</summary>
        public static readonly IReadOnlyList<string> BranchRoles = new[]
        {
            PharmacyManager, Pharmacist, Cashier
        };

        private static readonly Dictionary<string, string> Aliases =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["Manager"] = PharmacyManager,
                ["Pharmacy Manager"] = PharmacyManager,
                ["Branch Manager"] = PharmacyManager,
                ["Regular User"] = Customer,
                ["User"] = Customer,
                ["Customer"] = Customer,
                ["Client"] = Customer,
                ["Delivery"] = Deliveryman,
                ["Rider"] = Deliveryman,
                ["Deliveryman"] = Deliveryman,
                ["Pharmacist"] = Pharmacist,
                ["Cashier"] = Cashier,
                ["Staff"] = Cashier,
                ["Admin"] = Admin,
                ["Administrator"] = Admin
            };

        public static string? Normalize(string? role)
        {
            if (string.IsNullOrWhiteSpace(role))
            {
                return null;
            }

            var trimmed = role.Trim();
            return Aliases.TryGetValue(trimmed, out var canonical) ? canonical : trimmed;
        }

        /// <summary>
        /// Every stored spelling (including the canonical name) that normalizes to
        /// <paramref name="canonicalRole"/>. Used to filter role columns that were
        /// written before the vocabulary was unified.
        /// </summary>
        public static IReadOnlyList<string> SpellingsOf(string? canonicalRole)
        {
            var canonical = Normalize(canonicalRole);
            if (canonical == null)
            {
                return Array.Empty<string>();
            }

            var spellings = new List<string> { canonical };
            foreach (var alias in Aliases)
            {
                if (string.Equals(alias.Value, canonical, StringComparison.OrdinalIgnoreCase)
                    && !spellings.Contains(alias.Key, StringComparer.OrdinalIgnoreCase))
                {
                    spellings.Add(alias.Key);
                }
            }

            return spellings;
        }

        public static bool Is(string? candidate, string canonicalRole)
        {
            return string.Equals(Normalize(candidate), canonicalRole, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsAny(string? candidate, params string[] canonicalRoles)
        {
            var normalized = Normalize(candidate);
            return normalized != null
                && canonicalRoles.Any(r => string.Equals(normalized, r, StringComparison.OrdinalIgnoreCase));
        }

        public static bool IsBranchStaff(string? role) => IsAny(role, PharmacyManager, Pharmacist, Cashier);
    }

    public static class PermissionCodes
    {
        public const string PosSell = "pos.sell";
        public const string PosDiscount = "pos.discount";
        public const string PosVoidSale = "pos.void_sale";

        public const string InventoryView = "inventory.view";
        public const string InventoryAdd = "inventory.add";
        public const string InventoryEdit = "inventory.edit";
        public const string InventoryAdjustBatch = "inventory.adjust_batch";

        public const string PrescriptionVerify = "prescription.verify";
        public const string PrescriptionUpload = "prescription.upload";

        public const string OrderView = "order.view";
        public const string OrderFulfill = "order.fulfill";

        public const string DeliveryViewAssigned = "delivery.view_assigned";
        public const string DeliveryUpdateStatus = "delivery.update_status";

        public const string StaffView = "staff.view";
        public const string StaffCreate = "staff.create";
        public const string StaffPermissions = "staff.permissions";

        public const string B2BMediPlusAccess = "b2b.mediplus.access";

        public const string BranchOpenClose = "branch.open_close";

        public const string AuditView = "audit.view";
        public const string PlatformManage = "platform.manage";

        public static readonly IReadOnlyDictionary<string, string[]> ByCategory = new Dictionary<string, string[]>
        {
            ["POS"] = new[] { PosSell, PosDiscount, PosVoidSale },
            ["Inventory"] = new[] { InventoryView, InventoryAdd, InventoryEdit, InventoryAdjustBatch },
            ["Prescription"] = new[] { PrescriptionVerify, PrescriptionUpload },
            ["Order"] = new[] { OrderView, OrderFulfill },
            ["Delivery"] = new[] { DeliveryViewAssigned, DeliveryUpdateStatus },
            ["Staff"] = new[] { StaffView, StaffCreate, StaffPermissions },
            ["B2B"] = new[] { B2BMediPlusAccess },
            ["Branch"] = new[] { BranchOpenClose },
            ["Governance"] = new[] { AuditView, PlatformManage }
        };

        public static IEnumerable<string> All() => ByCategory.Values.SelectMany(codes => codes);
    }

    /// <summary>
    /// Default permission grants per role. Admin implicitly holds everything (see
    /// TenantRbacMiddleware), so only branch/customer roles are listed.
    /// </summary>
    public static class RoleDefaults
    {
        public static readonly IReadOnlyDictionary<string, string[]> Grants =
            new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
            {
                [ApplicationRoles.PharmacyManager] = new[]
                {
                    PermissionCodes.PosSell, PermissionCodes.PosDiscount, PermissionCodes.PosVoidSale,
                    PermissionCodes.InventoryView, PermissionCodes.InventoryAdd, PermissionCodes.InventoryEdit, PermissionCodes.InventoryAdjustBatch,
                    PermissionCodes.PrescriptionVerify,
                    PermissionCodes.OrderView, PermissionCodes.OrderFulfill,
                    PermissionCodes.DeliveryViewAssigned, PermissionCodes.DeliveryUpdateStatus,
                    PermissionCodes.StaffView, PermissionCodes.StaffCreate, PermissionCodes.StaffPermissions,
                    PermissionCodes.B2BMediPlusAccess, PermissionCodes.BranchOpenClose, PermissionCodes.AuditView
                },
                [ApplicationRoles.Pharmacist] = new[]
                {
                    PermissionCodes.InventoryView,
                    PermissionCodes.InventoryAdd, PermissionCodes.InventoryEdit, PermissionCodes.InventoryAdjustBatch,
                    PermissionCodes.PrescriptionVerify,
                    PermissionCodes.OrderView,
                    PermissionCodes.AuditView
                },
                [ApplicationRoles.Cashier] = new[]
                {
                    PermissionCodes.PosSell, PermissionCodes.PosDiscount,
                    PermissionCodes.InventoryView,
                    PermissionCodes.InventoryAdd,
                    PermissionCodes.OrderView
                },
                [ApplicationRoles.Deliveryman] = new[]
                {
                    PermissionCodes.DeliveryViewAssigned, PermissionCodes.DeliveryUpdateStatus
                },
                [ApplicationRoles.Customer] = new[]
                {
                    PermissionCodes.PrescriptionUpload
                }
            };
    }
}
