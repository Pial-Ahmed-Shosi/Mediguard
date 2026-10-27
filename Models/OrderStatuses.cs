namespace MediGuard.Models
{
    /// <summary>
    /// Order lifecycle values written to <see cref="Order.OrderStatus"/>.
    /// Readers must also accept the legacy values in <see cref="LegacyAccepted"/>
    /// because rows written before this file exists use them.
    /// </summary>
    public static class OrderStatuses
    {
        public const string PendingApproval = "PENDING_APPROVAL";
        public const string Approved = "APPROVED";
        public const string InPreparation = "IN_PREPARATION";
        public const string ReadyForPickup = "READY_FOR_PICKUP";
        public const string OutForDelivery = "OUT_FOR_DELIVERY";
        public const string Completed = "COMPLETED";
        public const string Cancelled = "CANCELLED";

        public static readonly IReadOnlyList<string> Lifecycle = new[]
        {
            PendingApproval, Approved, InPreparation, ReadyForPickup, OutForDelivery, Completed
        };

        /// <summary>Values previously written by Order.Status / Order.OrderStatus.</summary>
        private static readonly IReadOnlyDictionary<string, string> LegacyAccepted =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["PENDING"] = PendingApproval,
                ["PROCESSING"] = InPreparation,
                ["SHIPPED"] = OutForDelivery,
                ["DELIVERED"] = Completed,
                ["DONE"] = Completed
            };

        public static string Normalize(string? status)
        {
            if (string.IsNullOrWhiteSpace(status))
            {
                return PendingApproval;
            }

            var trimmed = status.Trim().ToUpperInvariant();
            return LegacyAccepted.TryGetValue(trimmed, out var canonical) ? canonical : trimmed;
        }

        /// <summary>All stored values that should count as <paramref name="canonical"/>.</summary>
        public static IEnumerable<string> MatchesFor(string canonical)
        {
            yield return canonical;

            foreach (var pair in LegacyAccepted)
            {
                if (string.Equals(pair.Value, canonical, StringComparison.OrdinalIgnoreCase))
                {
                    yield return pair.Key;
                }
            }
        }

        /// <summary>Orders still being worked, i.e. neither completed nor cancelled.</summary>
        public static readonly IReadOnlyList<string> OpenStates = Lifecycle
            .TakeWhile(s => s != Completed)
            .SelectMany(MatchesFor)
            .Concat(new[] { "PENDING", "PROCESSING" })
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <summary>Values written to <see cref="Order.DeliveryStatus"/>.</summary>
    public static class OrderDeliveryStatuses
    {
        public const string NotRequired = "NOT_REQUIRED";
        public const string Pending = "PENDING";
        public const string Assigned = "ASSIGNED";
        public const string PickedUp = "PICKED_UP";
        public const string InTransit = "IN_TRANSIT";
        public const string Delivered = "DELIVERED";
        public const string Cancelled = "CANCELLED";

        private static readonly IReadOnlyDictionary<string, string> LegacyAccepted =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["DONE"] = Delivered,
                ["COMPLETED"] = Delivered
            };

        public static string Normalize(string? status)
        {
            if (string.IsNullOrWhiteSpace(status))
            {
                return NotRequired;
            }

            var trimmed = status.Trim().ToUpperInvariant();
            return LegacyAccepted.TryGetValue(trimmed, out var canonical) ? canonical : trimmed;
        }

        public static IEnumerable<string> MatchesFor(string canonical)
        {
            yield return canonical;

            foreach (var pair in LegacyAccepted)
            {
                if (string.Equals(pair.Value, canonical, StringComparison.OrdinalIgnoreCase))
                {
                    yield return pair.Key;
                }
            }
        }
    }

    /// <summary>Values written to <see cref="Delivery.Status"/> on the deliveries table.</summary>
    public static class DeliveryStatuses
    {
        public const string Pending = "PENDING";
        public const string Assigned = "ASSIGNED";
        public const string PickedUp = "PICKED_UP";
        public const string InTransit = "IN_TRANSIT";
        public const string Done = "DONE";
        public const string Cancelled = "CANCELLED";

        public static IEnumerable<string> MatchesFor(string canonical)
        {
            yield return canonical;

            if (string.Equals(canonical, Done, StringComparison.OrdinalIgnoreCase))
            {
                yield return "COMPLETED";
                yield return "DELIVERED";
            }
        }
    }
}
