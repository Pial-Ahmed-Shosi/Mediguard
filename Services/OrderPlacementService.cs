using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MediGuard.Data;
using MediGuard.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace MediGuard.Services
{
    public class OrderPlacementOutcome
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
        public Guid OrderId { get; set; }
        public bool RequiresPrescription { get; set; }
    }

    public class CheckoutCompletionOutcome
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
        public Guid OrderId { get; set; }
        public bool IsPaid { get; set; }
        public string PaymentStatus { get; set; } = string.Empty;
        public string? TransactionId { get; set; }
        public bool RequiresPrescription { get; set; }
    }

    public class CheckoutRequest
    {
        public Guid OrderId { get; set; }

        /// <summary>COD, BKASH, NAGAD, ROCKET or CARD.</summary>
        public string Method { get; set; } = "COD";

        /// <summary>delivery or pickup.</summary>
        public string Fulfillment { get; set; } = "delivery";

        public string? DeliveryAddress { get; set; }
        public string? Phone { get; set; }
        public string? Instructions { get; set; }

        /// <summary>A stored instrument to charge instead of a freshly typed one.</summary>
        public Guid? SavedMethodId { get; set; }

        /// <summary>Mobile wallet number typed at checkout.</summary>
        public string? WalletAccount { get; set; }

        /// <summary>Card number typed at checkout; only the last four digits are kept.</summary>
        public string? CardNumber { get; set; }

        public bool SaveMethod { get; set; }
        public string? MethodLabel { get; set; }
    }

    public interface IOrderPlacementService
    {
        Task<OrderPlacementOutcome> PlaceOrderFromCartAsync(string userId);
        Task<CheckoutCompletionOutcome> CompleteCheckoutAsync(string userId, CheckoutRequest request);
    }

    /// <summary>
    /// Turns a cart into a real order: re-prices from the database, reserves stock with FEFO
    /// batch deduction, routes prescription orders for pharmacist verification and records the
    /// payment against the ledger.
    /// </summary>
    public class OrderPlacementService : IOrderPlacementService
    {
        private readonly ApplicationDbContext _context;
        private readonly ICartService _cart;
        private readonly IInventoryDeductionService _deduction;
        private readonly IPaymentService _payment;
        private readonly IConfiguration _configuration;
        private readonly ILogger<OrderPlacementService> _logger;

        public OrderPlacementService(
            ApplicationDbContext context,
            ICartService cart,
            IInventoryDeductionService deduction,
            IPaymentService payment,
            IConfiguration configuration,
            ILogger<OrderPlacementService> logger)
        {
            _context = context;
            _cart = cart;
            _deduction = deduction;
            _payment = payment;
            _configuration = configuration;
            _logger = logger;
        }

        public async Task<OrderPlacementOutcome> PlaceOrderFromCartAsync(string userId)
        {
            var cart = await _cart.GetCartAsync(userId);
            if (cart.IsEmpty)
            {
                return new OrderPlacementOutcome { Message = "Your cart is empty." };
            }

            var pharmacyId = cart.PharmacyId ?? Guid.Empty;
            if (pharmacyId == Guid.Empty)
            {
                return new OrderPlacementOutcome { Message = "The pharmacy for your cart could not be determined." };
            }

            var branchIsOpen = await _context.Pharmacies
                .Where(p => p.Id == pharmacyId)
                .Select(p => p.IsOpen)
                .FirstOrDefaultAsync();

            if (!branchIsOpen)
            {
                return new OrderPlacementOutcome
                {
                    Message = "This pharmacy branch is closed right now. You can keep your cart and order again once it reopens."
                };
            }

            var productIds = cart.Lines.Select(l => l.ProductId).ToList();
            var products = await _context.StorefrontProducts
                .Where(p => productIds.Contains(p.Id))
                .ToListAsync();
            var byId = products.ToDictionary(p => p.Id);

            var reservations = new List<(StorefrontProduct Product, int Quantity)>();

            foreach (var line in cart.Lines)
            {
                if (!byId.TryGetValue(line.ProductId, out var product) || !product.IsActive)
                {
                    return new OrderPlacementOutcome
                    {
                        Message = $"{line.MedicineName} is no longer on the storefront. Please remove it and search again."
                    };
                }

                if (product.MedicineId == null)
                {
                    return new OrderPlacementOutcome
                    {
                        Message = $"{line.MedicineName} is not linked to the pharmacy catalogue yet, so it cannot be ordered."
                    };
                }

                if (product.StockQuantity < line.Quantity)
                {
                    return new OrderPlacementOutcome
                    {
                        Message = $"Only {product.StockQuantity} unit(s) of {line.MedicineName} remain in stock."
                    };
                }

                reservations.Add((product, line.Quantity));
            }

            var order = new Order
            {
                PharmacyId = pharmacyId,
                UserId = userId,
                CustomerId = userId,
                OrderNumber = await GenerateOrderNumberAsync(),
                OrderType = "B2C_ONLINE",
                PaymentStatus = "UNPAID",
                PaymentMethod = "CASH",
                DeliveryStatus = OrderDeliveryStatuses.NotRequired,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            decimal subtotal = 0m;
            foreach (var (product, quantity) in reservations)
            {
                subtotal += Math.Round(product.UnitPrice * quantity, 2);
            }

            var deliveryFee = CartService.CalculateDeliveryFee(subtotal);
            order.Subtotal = subtotal;
            order.DeliveryFee = deliveryFee;
            order.TotalAmount = subtotal + deliveryFee;

            var needsPrescription = cart.Lines.Any(l => l.RequiresPrescription);
            order.Status = needsPrescription ? OrderStatuses.PendingApproval : OrderStatuses.Approved;
            order.OrderStatus = order.Status;

            using var transaction = await _context.Database.BeginTransactionAsync();

            _context.Orders.Add(order);

            foreach (var (product, quantity) in reservations)
            {
                var deductions = await _deduction.DeductStockFEFOAsync(
                    pharmacyId, product.MedicineId!.Value, quantity);

                foreach (var deduction in deductions)
                {
                    _context.OrderItems.Add(new OrderItem
                    {
                        OrderId = order.Id,
                        MedicineId = product.MedicineId.Value,
                        BatchId = deduction.BatchId,
                        Quantity = deduction.DeductedQuantity,
                        UnitPrice = product.UnitPrice,
                        TotalPrice = Math.Round(product.UnitPrice * deduction.DeductedQuantity, 2),
                        LineTotal = Math.Round(product.UnitPrice * deduction.DeductedQuantity, 2),
                        CreatedAt = DateTime.UtcNow
                    });
                }

                product.StockQuantity = Math.Max(0, product.StockQuantity - quantity);
            }

            var cartRows = await _context.CartItems.Where(c => c.UserId == userId).ToListAsync();
            _context.CartItems.RemoveRange(cartRows);

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            _logger.LogInformation(
                "Customer {UserId} placed order {OrderNumber} ({ItemCount} lines, {Total}).",
                userId, order.OrderNumber, cart.Lines.Count, order.TotalAmount);

            return new OrderPlacementOutcome
            {
                Success = true,
                Message = "Your order has been reserved.",
                OrderId = order.Id,
                RequiresPrescription = needsPrescription
            };
        }

        public async Task<CheckoutCompletionOutcome> CompleteCheckoutAsync(string userId, CheckoutRequest request)
        {
            var order = await _context.Orders
                .FirstOrDefaultAsync(o => o.Id == request.OrderId && o.CustomerId == userId);

            if (order == null)
            {
                return new CheckoutCompletionOutcome { Message = "That order could not be found." };
            }

            var requiresPrescription = string.Equals(
                OrderStatuses.Normalize(order.OrderStatus ?? order.Status),
                OrderStatuses.PendingApproval,
                StringComparison.Ordinal);

            if (string.Equals(order.PaymentStatus, "PAID", StringComparison.OrdinalIgnoreCase))
            {
                return new CheckoutCompletionOutcome
                {
                    Success = true,
                    Message = "This order is already paid.",
                    OrderId = order.Id,
                    IsPaid = true,
                    PaymentStatus = order.PaymentStatus,
                    RequiresPrescription = requiresPrescription
                };
            }

            var wantsDelivery = !string.Equals(request.Fulfillment, "pickup", StringComparison.OrdinalIgnoreCase);
            var phone = Trim(request.Phone);
            var address = Trim(request.DeliveryAddress);

            if (wantsDelivery)
            {
                if (string.IsNullOrWhiteSpace(address) || address.Length < 8)
                {
                    return new CheckoutCompletionOutcome
                    {
                        Message = "Please provide your full delivery address.",
                        OrderId = order.Id
                    };
                }

                if (!IsBangladeshiMobile(phone))
                {
                    return new CheckoutCompletionOutcome
                    {
                        Message = "Please provide a valid Bangladeshi mobile number for the rider.",
                        OrderId = order.Id
                    };
                }

                order.ShippingAddress = address;
                order.DeliveryStatus = OrderDeliveryStatuses.Pending;
                order.Notes = Trim(request.Instructions);

                await EnsureDeliveryRowAsync(order, userId, address, phone);
            }
            else
            {
                order.DeliveryStatus = OrderDeliveryStatuses.NotRequired;
                order.ShippingAddress = null;
                order.Notes = Trim(request.Instructions);
            }

            var method = NormaliseMethod(request.Method);
            var outcome = new CheckoutCompletionOutcome { OrderId = order.Id, RequiresPrescription = requiresPrescription };

            if (method == "COD")
            {
                order.PaymentMethod = "CASH";
                order.PaymentStatus = "UNPAID";
                order.UpdatedAt = DateTime.UtcNow;
                await _context.SaveChangesAsync();

                outcome.Success = true;
                outcome.IsPaid = false;
                outcome.PaymentStatus = "UNPAID";
                outcome.Message = $"Pay ৳{order.TotalAmount:N2} in cash when the rider hands over your medicines.";
                return outcome;
            }

            SavedPaymentMethod? saved = null;
            if (request.SavedMethodId is Guid savedId && savedId != Guid.Empty)
            {
                saved = await _context.SavedPaymentMethods
                    .FirstOrDefaultAsync(s => s.Id == savedId && s.UserId == userId);

                if (saved == null)
                {
                    await _context.SaveChangesAsync();
                    outcome.Message = "That saved payment method is no longer on your account. Please choose another.";
                    return outcome;
                }

                method = NormaliseMethod(saved.Provider);
            }

            string accountTail;

            if (saved != null)
            {
                accountTail = saved.AccountTail;
            }
            else if (method == "CARD")
            {
                var digits = Digits(request.CardNumber);

                if (digits.Length < 15)
                {
                    await _context.SaveChangesAsync();
                    outcome.Message = "Enter a valid card number (15 or 16 digits) or pick a saved card.";
                    return outcome;
                }

                accountTail = "**** " + digits.Substring(digits.Length - 4);
            }
            else
            {
                var wallet = Digits(request.WalletAccount);

                if (!IsBangladeshiMobile(wallet))
                {
                    await _context.SaveChangesAsync();
                    outcome.Message = $"Enter the {method} mobile number you want to pay from, or pick a saved wallet.";
                    return outcome;
                }

                accountTail = $"{wallet.Substring(0, 3)}**-**{wallet.Substring(wallet.Length - 3)}";
            }

            order.PaymentMethod = method == "CARD" ? "CARD" : "ONLINE";

            var intent = await _payment.CreatePaymentIntentAsync(order.Id, order.PharmacyId);
            if (!intent.Success)
            {
                await _context.SaveChangesAsync();
                outcome.Message = intent.ErrorMessage ?? "The payment could not be started. Cash on delivery is always available.";
                outcome.PaymentStatus = "FAILED";
                return outcome;
            }

            var payment = await _context.Payments
                .FirstOrDefaultAsync(p => p.GatewayTransactionId == intent.TransactionId);

            if (payment != null)
            {
                payment.Currency = "BDT";
                payment.PaymentMethod = method == "CARD" ? SavedPaymentMethod.KindCard : SavedPaymentMethod.KindWallet;
                payment.GatewayResponseJson = BuildGatewayResponse(method, accountTail, intent.TransactionId);
            }

            if (IsSandboxGateway())
            {
                if (payment != null)
                {
                    payment.Status = "SUCCESS";
                }

                order.PaymentStatus = "PAID";
                outcome.IsPaid = true;
                outcome.PaymentStatus = "SUCCESS";
                outcome.Message = $"Payment of ৳{order.TotalAmount:N2} confirmed against {accountTail}.";
            }
            else
            {
                outcome.PaymentStatus = "PENDING";
                outcome.Message = "Your payment is awaiting confirmation from the gateway.";
            }

            if (request.SaveMethod && saved == null)
            {
                await StoreMethodAsync(userId, method, accountTail, request.MethodLabel);
            }

            order.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            outcome.Success = true;
            outcome.TransactionId = intent.TransactionId;
            return outcome;
        }

        private async Task StoreMethodAsync(string userId, string method, string accountTail, string? label)
        {
            var isDuplicate = await _context.SavedPaymentMethods.AnyAsync(s =>
                s.UserId == userId && s.Provider == method && s.AccountTail == accountTail);

            if (isDuplicate)
            {
                return;
            }

            var hasOthers = await _context.SavedPaymentMethods.AnyAsync(s => s.UserId == userId);
            var trimmedLabel = Trim(label);

            _context.SavedPaymentMethods.Add(new SavedPaymentMethod
            {
                UserId = userId,
                Kind = method == "CARD" ? SavedPaymentMethod.KindCard : SavedPaymentMethod.KindWallet,
                Provider = method,
                Label = trimmedLabel?.Length > 120 ? trimmedLabel[..120] : trimmedLabel,
                AccountTail = accountTail,
                IsDefault = !hasOthers,
                CreatedAt = DateTime.UtcNow
            });
        }

        private static string BuildGatewayResponse(string method, string? accountTail, string? transactionId) =>
            $"{{\"provider\":\"{method}\",\"account\":\"{accountTail}\",\"transactionId\":\"{transactionId}\",\"environment\":\"sandbox\"}}";

        private static string Digits(string? value) =>
            new string((value ?? string.Empty).Where(char.IsDigit).ToArray());

        private async Task EnsureDeliveryRowAsync(Order order, string userId, string address, string? phone)
        {
            var existing = await _context.Deliveries.FirstOrDefaultAsync(d => d.OrderId == order.Id);
            if (existing != null)
            {
                existing.DeliveryAddress = address;
                existing.RecipientPhone = phone;
                existing.Status = DeliveryStatuses.Pending;
                existing.UpdatedAt = DateTime.UtcNow;
                return;
            }

            var customerName = await _context.Users
                .Where(u => u.Id == userId)
                .Select(u => u.FullName)
                .FirstOrDefaultAsync();

            _context.Deliveries.Add(new Delivery
            {
                PharmacyId = order.PharmacyId,
                OrderId = order.Id,
                DeliveryType = "B2C",
                Status = DeliveryStatuses.Pending,
                RecipientName = customerName,
                RecipientPhone = phone,
                DeliveryAddress = address,
                AssignedAt = null,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });
        }

        private async Task<string> GenerateOrderNumberAsync()
        {
            for (var attempt = 0; attempt < 5; attempt++)
            {
                var candidate = $"MG-{DateTime.UtcNow:yyMMdd}-{RandomCode()}";
                if (!await _context.Orders.AnyAsync(o => o.OrderNumber == candidate))
                {
                    return candidate;
                }
            }

            return $"MG-{DateTime.UtcNow:yyMMddHHmmss}-{RandomCode()}";
        }

        private static string RandomCode()
        {
            const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
            var chars = new char[4];
            for (var i = 0; i < chars.Length; i++)
            {
                chars[i] = alphabet[Random.Shared.Next(alphabet.Length)];
            }
            return new string(chars);
        }

        private static string NormaliseMethod(string? method)
        {
            var value = (method ?? string.Empty).Trim().ToUpperInvariant();
            return value switch
            {
                "COD" or "CASH" or "CASH_ON_DELIVERY" or "CASH ON DELIVERY" => "COD",
                "BKASH" => "BKASH",
                "NAGAD" => "NAGAD",
                "ROCKET" => "ROCKET",
                "CARD" or "ONLINE" or "STRIPE" => "CARD",
                _ => "COD"
            };
        }

        private static bool IsBangladeshiMobile(string? phone)
        {
            if (string.IsNullOrWhiteSpace(phone))
            {
                return false;
            }

            var digits = new string(phone.Where(char.IsDigit).ToArray());

            // Accept the local (01XXXXXXXXX) and country-coded (+8801XXXXXXXXX) forms.
            var normalized = digits.StartsWith("880", StringComparison.Ordinal)
                ? "0" + digits.Substring(3)
                : digits;

            return normalized.Length == 11
                && normalized.StartsWith("01", StringComparison.Ordinal)
                && normalized.Skip(2).All(char.IsDigit);
        }

        private bool IsSandboxGateway()
        {
            var explicitSandbox = _configuration["PaymentGateway:Sandbox"];
            if (!string.IsNullOrWhiteSpace(explicitSandbox))
            {
                return string.Equals(explicitSandbox, "true", StringComparison.OrdinalIgnoreCase);
            }

            return string.IsNullOrWhiteSpace(_configuration["Stripe:PublishableKey"]);
        }

        private static string? Trim(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
