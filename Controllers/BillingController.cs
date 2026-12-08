using System.ComponentModel.DataAnnotations;
using Hotel_Management_System_Backend_dotNet.Common.Constants;
using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Entities.Authorization;
using Hotel_Management_System_Backend_dotNet.Hubs;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class BillingController(
        ApplicationDbContext dbContext,
        UserManager<ApplicationUser> userManager,
        IAuditService auditService,
        INotificationDispatcher notificationDispatcher,
        IHubContext<DashboardHub> hubContext) : ControllerBase
    {
        private readonly ApplicationDbContext _dbContext = dbContext;
        private readonly UserManager<ApplicationUser> _userManager = userManager;
        private readonly IAuditService _auditService = auditService;
        private readonly INotificationDispatcher _notificationDispatcher = notificationDispatcher;
        private readonly IHubContext<DashboardHub> _hubContext = hubContext;

        private const string BillingRoles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.FrontDeskManager},{Roles.FinanceManager}";

        public sealed class AddFolioChargeDto
        {
            [Required, MaxLength(200)]
            public string Description { get; set; } = string.Empty;

            [MaxLength(60)]
            public string Category { get; set; } = "Incidental";

            public int Quantity { get; set; } = 1;
            public decimal UnitPrice { get; set; }
            public decimal? Amount { get; set; }
        }

        public sealed class RecordFolioPaymentDto
        {
            [Required, MaxLength(30)]
            public string TransactionType { get; set; } = "Payment"; // Payment | Deposit | Refund

            [Required, MaxLength(50)]
            public string PaymentMethod { get; set; } = "Cash";

            public decimal Amount { get; set; }

            [MaxLength(100)]
            public string? ReferenceNumber { get; set; }

            [MaxLength(400)]
            public string? Notes { get; set; }
        }

        private static (decimal RoomCharges, decimal IncidentalCharges, decimal Discounts, decimal RoomServiceCharges, decimal TotalCharges, decimal TotalPaid, decimal TotalRefunded, decimal NetPaid, decimal BalanceDue, string PaymentStatus)
            ComputeFolioNumbers(Booking b, List<RoomServiceOrder> roomServiceOrders)
        {
            var roomCharges = (decimal)b.TotalPrice + b.TaxAmount;
            var incidentalCharges = b.FolioCharges.Where(c => c.Amount >= 0m).Sum(c => c.Amount);
            var chargeDiscounts = Math.Abs(b.FolioCharges.Where(c => c.Amount < 0m).Sum(c => c.Amount));
            var totalDiscounts = b.DiscountAmount + chargeDiscounts;
            var roomServiceCharges = roomServiceOrders
                .Where(o => o.Status != "Cancelled" && o.PaymentStatus == "RoomCharge")
                .Sum(o => o.TotalAmount);

            var totalCharges = Math.Max(0m, roomCharges + incidentalCharges + roomServiceCharges - totalDiscounts);

            var paidRows = b.FolioPayments.Where(p => !string.Equals(p.TransactionType, "Refund", StringComparison.OrdinalIgnoreCase)).Sum(p => p.Amount);
            var refundRows = b.FolioPayments.Where(p => string.Equals(p.TransactionType, "Refund", StringComparison.OrdinalIgnoreCase)).Sum(p => p.Amount);

            var isLegacyWebsite = string.Equals(b.BookingSource, "Website", StringComparison.OrdinalIgnoreCase) &&
                                  (b.Status == BookingStatus.Confirmed || b.Status == BookingStatus.CheckedIn || b.Status == BookingStatus.Completed);

            if ((b.PaidAt.HasValue || isLegacyWebsite) && b.FolioPayments.Count == 0)
            {
                paidRows = Math.Max(0m, roomCharges - b.DiscountAmount);
            }

            var netPaid = paidRows - refundRows;
            var balanceDue = Math.Max(0m, totalCharges - netPaid);

            var paymentStatus = refundRows > 0m && netPaid <= 0m
                ? "Refunded"
                : balanceDue <= 0m && (netPaid > 0m || totalCharges == 0m)
                    ? "Paid"
                    : netPaid > 0m
                        ? "Partial"
                        : "Unpaid";

            return (roomCharges, incidentalCharges, totalDiscounts, roomServiceCharges, totalCharges, paidRows, refundRows, netPaid, balanceDue, paymentStatus);
        }

        [HttpGet("folios")]
        [Authorize(Roles = BillingRoles)]
        public async Task<IActionResult> GetFolios(
            [FromQuery] string? search,
            [FromQuery] string? status,
            [FromQuery] bool outstandingOnly = false,
            [FromQuery] int limit = 150,
            CancellationToken cancellationToken = default)
        {
            var bookings = await _dbContext.Bookings
                .AsNoTracking()
                .Include(b => b.Room)
                .Include(b => b.FolioCharges)
                .Include(b => b.FolioPayments)
                .Where(b => b.Status != BookingStatus.Cancelled && b.Status != BookingStatus.NoShow)
                .OrderByDescending(b => b.CreatedAt)
                .Take(limit)
                .ToListAsync(cancellationToken);

            var bookingIds = bookings.Select(b => b.Id).ToList();
            var rsOrders = await _dbContext.RoomServiceOrders
                .AsNoTracking()
                .Where(o => o.BookingId.HasValue && bookingIds.Contains(o.BookingId.Value) && o.Status != "Cancelled")
                .ToListAsync(cancellationToken);

            var ordersByBooking = rsOrders.GroupBy(o => o.BookingId!.Value).ToDictionary(g => g.Key, g => g.ToList());

            var folios = bookings.Select(b =>
            {
                ordersByBooking.TryGetValue(b.Id, out var orders);
                var calc = ComputeFolioNumbers(b, orders ?? []);
                return new
                {
                    bookingId = b.Id,
                    confirmationNumber = $"VEL-{b.Id.ToString()[..8].ToUpperInvariant()}",
                    guestName = b.GuestName,
                    guestEmail = b.GuestEmail,
                    guestPhone = b.GuestPhone,
                    roomNumber = b.Room?.RoomNumber ?? 0,
                    roomName = b.Room?.Name ?? "Room",
                    roomCategory = b.Room?.Category ?? "Standard",
                    checkInDate = b.CheckInDate,
                    checkOutDate = b.CheckOutDate,
                    bookingStatus = b.Status.ToString(),
                    bookingSource = b.BookingSource,
                    roomCharges = calc.RoomCharges,
                    incidentalCharges = calc.IncidentalCharges,
                    roomServiceCharges = calc.RoomServiceCharges,
                    discounts = calc.Discounts,
                    totalCharges = calc.TotalCharges,
                    totalPaid = calc.TotalPaid,
                    totalRefunded = calc.TotalRefunded,
                    netPaid = calc.NetPaid,
                    balanceDue = calc.BalanceDue,
                    paymentStatus = calc.PaymentStatus,
                    updatedAt = b.UpdatedAt
                };
            }).AsEnumerable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLowerInvariant();
                folios = folios.Where(f =>
                    f.guestName.ToLowerInvariant().Contains(term) ||
                    f.guestEmail.ToLowerInvariant().Contains(term) ||
                    f.confirmationNumber.ToLowerInvariant().Contains(term) ||
                    f.roomNumber.ToString().Contains(term));
            }

            if (!string.IsNullOrWhiteSpace(status) && !status.Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                folios = folios.Where(f => f.paymentStatus.Equals(status.Trim(), StringComparison.OrdinalIgnoreCase));
            }

            if (outstandingOnly)
            {
                folios = folios.Where(f => f.balanceDue > 0m);
            }

            return Ok(folios.ToList());
        }

        [HttpGet("folios/{bookingId:guid}")]
        public async Task<IActionResult> GetFolioByBooking(Guid bookingId, CancellationToken cancellationToken)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user is null) return Unauthorized();

            var booking = await _dbContext.Bookings
                .AsNoTracking()
                .Include(b => b.Room)
                .Include(b => b.FolioCharges)
                .Include(b => b.FolioPayments)
                .FirstOrDefaultAsync(b => b.Id == bookingId, cancellationToken);

            if (booking is null) return NotFound(new { message = "Folio reservation not found." });

            var isBillingStaff = User.IsInRole(Roles.SuperAdmin) || User.IsInRole(Roles.Admin) || User.IsInRole(Roles.FrontDeskManager) || User.IsInRole(Roles.FinanceManager);
            if (!isBillingStaff && booking.UserId != user.Id)
            {
                return Forbid();
            }

            var orders = await _dbContext.RoomServiceOrders
                .AsNoTracking()
                .Where(o => o.BookingId == bookingId && o.Status != "Cancelled")
                .OrderBy(o => o.OrderTime)
                .ToListAsync(cancellationToken);

            var calc = ComputeFolioNumbers(booking, orders);
            var nights = Math.Max(1, booking.CheckOutDate.DayNumber - booking.CheckInDate.DayNumber);

            var lineItems = new List<object>
            {
                new
                {
                    id = booking.Id.ToString(),
                    source = "RoomStay",
                    removable = false,
                    category = "Room",
                    description = $"Room #{booking.Room?.RoomNumber ?? 0} ({booking.Room?.Name ?? "Accommodation"}) — {nights} night(s)",
                    quantity = nights,
                    unitPrice = nights > 0 ? Math.Round((decimal)booking.TotalPrice / nights, 2) : (decimal)booking.TotalPrice,
                    amount = (decimal)booking.TotalPrice,
                    date = booking.CreatedAt
                }
            };

            if (booking.TaxAmount > 0m)
            {
                lineItems.Add(new
                {
                    id = "tax-" + booking.Id,
                    source = "Tax",
                    removable = false,
                    category = "Tax",
                    description = "Taxes & Service Surcharge",
                    quantity = 1,
                    unitPrice = booking.TaxAmount,
                    amount = booking.TaxAmount,
                    date = booking.CreatedAt
                });
            }

            if (booking.DiscountAmount > 0m)
            {
                lineItems.Add(new
                {
                    id = "disc-" + booking.Id,
                    source = "Discount",
                    removable = false,
                    category = "Discount",
                    description = "Applied Reservation Discount",
                    quantity = 1,
                    unitPrice = -booking.DiscountAmount,
                    amount = -booking.DiscountAmount,
                    date = booking.CreatedAt
                });
            }

            foreach (var ord in orders.Where(o => o.PaymentStatus == "RoomCharge"))
            {
                lineItems.Add(new
                {
                    id = ord.Id.ToString(),
                    source = "RoomService",
                    removable = false,
                    category = "RoomService",
                    description = $"Room Service #{ord.OrderNumber}: {ord.ItemsSummary}",
                    quantity = 1,
                    unitPrice = ord.TotalAmount,
                    amount = ord.TotalAmount,
                    date = ord.OrderTime
                });
            }

            foreach (var ch in booking.FolioCharges.OrderBy(c => c.ChargeDate))
            {
                lineItems.Add(new
                {
                    id = ch.Id.ToString(),
                    source = "ManualCharge",
                    removable = true,
                    category = ch.Category,
                    description = ch.Description,
                    quantity = ch.Quantity,
                    unitPrice = ch.UnitPrice,
                    amount = ch.Amount,
                    date = ch.ChargeDate
                });
            }

            var paymentsList = booking.FolioPayments
                .OrderByDescending(p => p.PaidAt)
                .Select(p => (object)new
                {
                    id = p.Id,
                    transactionType = p.TransactionType,
                    paymentMethod = p.PaymentMethod,
                    amount = p.Amount,
                    referenceNumber = p.ReferenceNumber,
                    notes = p.Notes,
                    paidAt = p.PaidAt
                })
                .ToList();

            if (paymentsList.Count == 0 && booking.PaidAt.HasValue)
            {
                paymentsList.Add(new
                {
                    id = booking.Id,
                    transactionType = "Payment",
                    paymentMethod = booking.PaymentMethod ?? "SSLCommerz",
                    amount = Math.Max(0m, calc.RoomCharges - booking.DiscountAmount),
                    referenceNumber = booking.TransactionId ?? ("VEL-" + booking.Id.ToString()[..8].ToUpperInvariant()),
                    notes = "Recorded booking payment",
                    paidAt = booking.PaidAt.Value
                });
            }

            return Ok(new
            {
                bookingId = booking.Id,
                confirmationNumber = $"VEL-{booking.Id.ToString()[..8].ToUpperInvariant()}",
                guestName = booking.GuestName,
                guestEmail = booking.GuestEmail,
                guestPhone = booking.GuestPhone,
                roomNumber = booking.Room?.RoomNumber ?? 0,
                roomName = booking.Room?.Name ?? "Room",
                roomCategory = booking.Room?.Category ?? "Standard",
                checkInDate = booking.CheckInDate,
                checkOutDate = booking.CheckOutDate,
                nights,
                bookingStatus = booking.Status.ToString(),
                bookingSource = booking.BookingSource,
                summary = new
                {
                    roomCharges = calc.RoomCharges,
                    incidentalCharges = calc.IncidentalCharges,
                    roomServiceCharges = calc.RoomServiceCharges,
                    discounts = calc.Discounts,
                    totalCharges = calc.TotalCharges,
                    totalPaid = calc.TotalPaid,
                    totalRefunded = calc.TotalRefunded,
                    netPaid = calc.NetPaid,
                    balanceDue = calc.BalanceDue,
                    paymentStatus = calc.PaymentStatus
                },
                charges = lineItems,
                payments = paymentsList
            });
        }

        [HttpPost("folios/{bookingId:guid}/charges")]
        [Authorize(Roles = BillingRoles)]
        public async Task<IActionResult> AddCharge(Guid bookingId, [FromBody] AddFolioChargeDto dto, CancellationToken cancellationToken)
        {
            var booking = await _dbContext.Bookings
                .Include(b => b.Room)
                .Include(b => b.FolioCharges)
                .Include(b => b.FolioPayments)
                .FirstOrDefaultAsync(b => b.Id == bookingId, cancellationToken);

            if (booking is null) return NotFound(new { message = "Reservation not found." });

            if (booking.Status is BookingStatus.Cancelled or BookingStatus.NoShow)
            {
                return BadRequest(new { message = $"Cannot post charges to a '{booking.Status}' reservation." });
            }

            var user = await _userManager.GetUserAsync(User);
            var isDiscount = string.Equals(dto.Category, "Discount", StringComparison.OrdinalIgnoreCase);
            var qty = Math.Max(1, dto.Quantity);
            var rawAmount = dto.Amount ?? (dto.UnitPrice * qty);
            if (!isDiscount && rawAmount <= 0m)
            {
                return BadRequest(new { message = "Charge amount must be positive (use category 'Discount' for credits)." });
            }

            var finalAmount = isDiscount && rawAmount > 0m
                ? -rawAmount
                : rawAmount;

            // Materialize implicit legacy room payment before adding folio charge so paid credit is preserved
            var isLegacyWeb = string.Equals(booking.BookingSource, "Website", StringComparison.OrdinalIgnoreCase) &&
                              booking.Status is BookingStatus.Confirmed or BookingStatus.CheckedIn or BookingStatus.Completed;
            if ((booking.PaidAt.HasValue || isLegacyWeb) && booking.FolioPayments.Count == 0)
            {
                var implicitPaid = Math.Max(0m, (decimal)booking.TotalPrice + booking.TaxAmount - booking.DiscountAmount);
                if (implicitPaid > 0m)
                {
                    var initialRow = new FolioPayment
                    {
                        BookingId = bookingId,
                        TransactionType = "Payment",
                        PaymentMethod = booking.PaymentMethod ?? "SSLCommerz",
                        Amount = implicitPaid,
                        ReferenceNumber = booking.BankTransactionId ?? booking.TransactionId ?? $"INITIAL-{booking.Id.ToString("N")[..6].ToUpperInvariant()}",
                        Notes = "Materialized initial room payment before incidental posting",
                        ProcessedByUserId = user?.Id,
                        PaidAt = booking.PaidAt ?? booking.CreatedAt
                    };
                    _dbContext.FolioPayments.Add(initialRow);
                }
            }

            var charge = new FolioCharge
            {
                BookingId = bookingId,
                Description = dto.Description.Trim(),
                Category = string.IsNullOrWhiteSpace(dto.Category) ? "Incidental" : dto.Category.Trim(),
                Quantity = qty,
                UnitPrice = dto.UnitPrice,
                Amount = finalAmount,
                PostedByUserId = user?.Id,
                ChargeDate = DateTime.UtcNow
            };

            _dbContext.FolioCharges.Add(charge);
            var ordersForCalc = await _dbContext.RoomServiceOrders
                .AsNoTracking()
                .Where(o => o.BookingId == bookingId && o.Status != "Cancelled")
                .ToListAsync(cancellationToken);
            var recalc = ComputeFolioNumbers(booking, ordersForCalc);
            if (recalc.BalanceDue > 0m)
            {
                booking.PaidAt = null;
            }
            booking.UpdatedAt = DateTime.UtcNow;
            await _dbContext.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                action: "AddFolioCharge",
                category: "Billing",
                entityName: "FolioCharge",
                entityId: charge.Id.ToString(),
                details: $"Posted ৳{finalAmount:N0} ({charge.Category}: {charge.Description}) to folio for Room #{booking.Room?.RoomNumber ?? 0} ({booking.GuestName})"
            );

            return Ok(new
            {
                id = charge.Id,
                bookingId = charge.BookingId,
                category = charge.Category,
                description = charge.Description,
                quantity = charge.Quantity,
                unitPrice = charge.UnitPrice,
                amount = charge.Amount,
                chargeDate = charge.ChargeDate
            });
        }

        [HttpDelete("charges/{chargeId:guid}")]
        [Authorize(Roles = BillingRoles)]
        public async Task<IActionResult> RemoveCharge(Guid chargeId, CancellationToken cancellationToken)
        {
            var charge = await _dbContext.FolioCharges.FirstOrDefaultAsync(c => c.Id == chargeId, cancellationToken);
            if (charge is null) return NotFound(new { message = "Folio charge not found." });

            _dbContext.FolioCharges.Remove(charge);
            await _dbContext.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                action: "RemoveFolioCharge",
                category: "Billing",
                entityName: "FolioCharge",
                entityId: chargeId.ToString(),
                details: $"Removed folio charge '{charge.Description}' (৳{charge.Amount:N0})"
            );

            return Ok(new { message = "Folio charge removed." });
        }

        [HttpPost("folios/{bookingId:guid}/payments")]
        [Authorize(Roles = BillingRoles)]
        public async Task<IActionResult> RecordPayment(Guid bookingId, [FromBody] RecordFolioPaymentDto dto, CancellationToken cancellationToken)
        {
            if (dto.Amount <= 0m) return BadRequest(new { message = "Amount must be greater than zero." });

            var booking = await _dbContext.Bookings
                .Include(b => b.Room)
                .Include(b => b.FolioCharges)
                .Include(b => b.FolioPayments)
                .FirstOrDefaultAsync(b => b.Id == bookingId, cancellationToken);

            if (booking is null) return NotFound(new { message = "Reservation not found." });

            var staffUser = await _userManager.GetUserAsync(User);
            var txnType = dto.TransactionType.Trim();
            if (!new[] { "Payment", "Deposit", "Refund" }.Contains(txnType, StringComparer.OrdinalIgnoreCase))
            {
                return BadRequest(new { message = "TransactionType must be Payment, Deposit, or Refund." });
            }

            var normalizedType = char.ToUpperInvariant(txnType[0]) + txnType[1..].ToLowerInvariant();
            var isRefund = normalizedType == "Refund";

            if (!isRefund && booking.Status is BookingStatus.Cancelled or BookingStatus.NoShow)
            {
                return BadRequest(new { message = $"Cannot record payments for a '{booking.Status}' reservation." });
            }

            var orders = await _dbContext.RoomServiceOrders
                .Where(o => o.BookingId == bookingId && o.Status != "Cancelled")
                .ToListAsync(cancellationToken);

            // Materialize implicit legacy paid room credit before altering FolioPayments
            var isLegacyWebPay = string.Equals(booking.BookingSource, "Website", StringComparison.OrdinalIgnoreCase) &&
                                 booking.Status is BookingStatus.Confirmed or BookingStatus.CheckedIn or BookingStatus.Completed;
            if ((booking.PaidAt.HasValue || isLegacyWebPay) && booking.FolioPayments.Count == 0)
            {
                var implicitRoomPaid = Math.Max(0m, (decimal)booking.TotalPrice + booking.TaxAmount - booking.DiscountAmount);
                if (implicitRoomPaid > 0m)
                {
                    var initialPay = new FolioPayment
                    {
                        BookingId = bookingId,
                        TransactionType = "Payment",
                        PaymentMethod = booking.PaymentMethod ?? "SSLCommerz",
                        Amount = implicitRoomPaid,
                        ReferenceNumber = booking.BankTransactionId ?? booking.TransactionId ?? $"INITIAL-{booking.Id.ToString("N")[..6].ToUpperInvariant()}",
                        Notes = "Materialized initial room payment prior to folio transaction",
                        ProcessedByUserId = staffUser?.Id,
                        PaidAt = booking.PaidAt ?? booking.CreatedAt
                    };
                    _dbContext.FolioPayments.Add(initialPay);
                }
            }

            var preCalc = ComputeFolioNumbers(booking, orders);
            if (isRefund && dto.Amount > preCalc.NetPaid)
            {
                return BadRequest(new { message = $"Refund amount (৳{dto.Amount:N0}) cannot exceed net paid balance (৳{preCalc.NetPaid:N0})." });
            }

            var refNo = string.IsNullOrWhiteSpace(dto.ReferenceNumber)
                ? (isRefund ? "REF-" : "PAY-") + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()
                : dto.ReferenceNumber.Trim();

            var payment = new FolioPayment
            {
                BookingId = bookingId,
                TransactionType = normalizedType,
                PaymentMethod = dto.PaymentMethod.Trim(),
                Amount = dto.Amount,
                ReferenceNumber = refNo,
                Notes = dto.Notes?.Trim(),
                ProcessedByUserId = staffUser?.Id,
                PaidAt = DateTime.UtcNow
            };

            _dbContext.FolioPayments.Add(payment);

            _dbContext.FinanceTransactions.Add(new FinanceTransaction
            {
                Type = isRefund ? "Expense" : "Income",
                Category = isRefund ? "Refund" : "RoomBooking",
                Title = $"{normalizedType}: Room #{booking.Room?.RoomNumber ?? 0} — {booking.GuestName}",
                Description = $"{dto.PaymentMethod} Ref {refNo}. {dto.Notes}".Trim(),
                Amount = dto.Amount,
                PaymentMethod = dto.PaymentMethod.Trim(),
                ReferenceType = "Booking",
                ReferenceId = booking.Id.ToString(),
                RecordedByUserId = staffUser?.Id,
                TransactionDate = DateTime.UtcNow
            });

            var calc = ComputeFolioNumbers(booking, orders);
            if (!isRefund && calc.BalanceDue <= 0m)
            {
                booking.PaidAt ??= DateTime.UtcNow;
                booking.PaymentMethod = dto.PaymentMethod.Trim();
                foreach (var ord in orders.Where(o => o.PaymentStatus == "RoomCharge"))
                {
                    ord.PaymentStatus = "Paid";
                    ord.PaymentMethod = dto.PaymentMethod.Trim();
                }
            }
            booking.UpdatedAt = DateTime.UtcNow;

            await _dbContext.SaveChangesAsync(cancellationToken);

            await _notificationDispatcher.DispatchToStaffAsync(
                new NotificationDispatchRequest(
                    Title: $"Folio {normalizedType}: {booking.GuestName}",
                    Message: $"৳{dto.Amount:N0} {normalizedType.ToLowerInvariant()} recorded via {dto.PaymentMethod} for Room #{booking.Room?.RoomNumber ?? 0}.",
                    Type: "payment",
                    Link: "/pms/billing"
                ),
                targetRole: $"{Roles.FrontDeskManager},{Roles.FinanceManager}",
                saveToDatabase: true,
                cancellationToken: cancellationToken);

            await _auditService.LogAsync(
                action: $"Folio{normalizedType}",
                category: "Billing",
                entityName: "FolioPayment",
                entityId: payment.Id.ToString(),
                details: $"Recorded {normalizedType} of ৳{dto.Amount:N0} ({dto.PaymentMethod}) for {booking.GuestName} (Ref {refNo})"
            );

            await _hubContext.Clients.Group(DashboardHub.GroupName).SendAsync(
                "DashboardUpdated",
                new { type = "folio", bookingId, transactionType = normalizedType, amount = dto.Amount },
                cancellationToken);

            return Ok(new
            {
                payment = new
                {
                    id = payment.Id,
                    bookingId = payment.BookingId,
                    transactionType = payment.TransactionType,
                    paymentMethod = payment.PaymentMethod,
                    amount = payment.Amount,
                    referenceNumber = payment.ReferenceNumber,
                    notes = payment.Notes,
                    paidAt = payment.PaidAt
                },
                balanceDue = calc.BalanceDue,
                paymentStatus = calc.PaymentStatus
            });
        }

        [HttpGet("transactions")]
        [Authorize(Roles = BillingRoles)]
        public async Task<IActionResult> GetTransactions(
            [FromQuery] string? type,
            [FromQuery] string? method,
            [FromQuery] int limit = 150,
            CancellationToken cancellationToken = default)
        {
            var query = _dbContext.FolioPayments
                .AsNoTracking()
                .Include(p => p.Booking)
                    .ThenInclude(b => b!.Room)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(type) && !type.Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(p => p.TransactionType.ToLower() == type.Trim().ToLower());
            }

            if (!string.IsNullOrWhiteSpace(method) && !method.Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(p => p.PaymentMethod.ToLower().Contains(method.Trim().ToLower()));
            }

            var list = await query
                .OrderByDescending(p => p.PaidAt)
                .Take(limit)
                .Select(p => new
                {
                    p.Id,
                    p.BookingId,
                    ConfirmationNumber = "VEL-" + p.BookingId.ToString().Substring(0, 8).ToUpper(),
                    GuestName = p.Booking != null ? p.Booking.GuestName : "Guest",
                    RoomNumber = p.Booking != null && p.Booking.Room != null ? p.Booking.Room.RoomNumber : 0,
                    p.TransactionType,
                    p.PaymentMethod,
                    p.Amount,
                    p.ReferenceNumber,
                    p.Notes,
                    p.PaidAt
                })
                .ToListAsync(cancellationToken);

            return Ok(list);
        }

        [HttpGet("summary")]
        [Authorize(Roles = BillingRoles)]
        public async Task<IActionResult> GetBillingSummary(CancellationToken cancellationToken)
        {
            var bookings = await _dbContext.Bookings
                .AsNoTracking()
                .Include(b => b.FolioCharges)
                .Include(b => b.FolioPayments)
                .Where(b => b.Status != BookingStatus.Cancelled && b.Status != BookingStatus.NoShow)
                .ToListAsync(cancellationToken);

            var orders = await _dbContext.RoomServiceOrders
                .AsNoTracking()
                .Where(o => o.BookingId.HasValue && o.Status != "Cancelled")
                .ToListAsync(cancellationToken);

            var ordersByBooking = orders.GroupBy(o => o.BookingId!.Value).ToDictionary(g => g.Key, g => g.ToList());

            decimal totalCharges = 0m, totalCollected = 0m, totalRefunds = 0m, totalOutstanding = 0m;
            int openFolios = 0, paidFolios = 0;

            foreach (var b in bookings)
            {
                ordersByBooking.TryGetValue(b.Id, out var bOrders);
                var calc = ComputeFolioNumbers(b, bOrders ?? []);
                totalCharges += calc.TotalCharges;
                totalCollected += calc.TotalPaid;
                totalRefunds += calc.TotalRefunded;
                totalOutstanding += calc.BalanceDue;
                if (calc.BalanceDue > 0m) openFolios++; else paidFolios++;
            }

            var today = DateTime.UtcNow.Date;
            var todayCollected = await _dbContext.FolioPayments
                .AsNoTracking()
                .Where(p => p.PaidAt >= today && p.TransactionType != "Refund")
                .SumAsync(p => (decimal?)p.Amount, cancellationToken) ?? 0m;

            return Ok(new
            {
                totalCharges,
                totalCollected,
                totalRefunds,
                netCollected = totalCollected - totalRefunds,
                totalOutstanding,
                openFolios,
                paidFolios,
                todayCollected
            });
        }
    }
}
