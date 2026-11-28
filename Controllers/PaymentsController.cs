using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Entities.Authorization;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class PaymentsController(
        ApplicationDbContext dbContext,
        ISSLCommerzService sslCommerzService,
        IConfiguration configuration,
        IAuditService auditService,
        IEmailService emailService,
        INotificationDispatcher notificationDispatcher,
        ILogger<PaymentsController> logger) : ControllerBase
    {
        private readonly ApplicationDbContext _dbContext = dbContext;
        private readonly ISSLCommerzService _sslCommerzService = sslCommerzService;
        private readonly IConfiguration _configuration = configuration;
        private readonly IAuditService _auditService = auditService;
        private readonly IEmailService _emailService = emailService;
        private readonly INotificationDispatcher _notificationDispatcher = notificationDispatcher;
        private readonly ILogger<PaymentsController> _logger = logger;

        private string GetFrontendBaseUrl()
        {
            return (_configuration["Frontend:BaseUrl"] ?? "http://localhost:3000").TrimEnd('/');
        }

        private async Task DispatchBookingConfirmedNotificationsAsync(Booking booking)
        {
            var confNumber = $"VEL-{booking.Id.ToString()[..8].ToUpperInvariant()}";
            var nights = Math.Max(1, booking.CheckOutDate.DayNumber - booking.CheckInDate.DayNumber);
            var (emailAllowed, _) = await _notificationDispatcher.GetChannelPermissionsAsync(
                booking.UserId,
                NotificationCategory.BookingUpdates);

            if (emailAllowed && !string.IsNullOrWhiteSpace(booking.GuestEmail))
            {
                try
                {
                    await _emailService.SendBookingConfirmationAsync(
                        booking.GuestEmail,
                        new BookingEmailPayload(
                            BookingId: booking.Id,
                            ConfirmationNumber: confNumber,
                            GuestName: booking.GuestName,
                            RoomName: booking.Room?.Name ?? "Hotel Velora Suite",
                            RoomCategory: booking.Room?.Category ?? "Luxury",
                            RoomNumber: booking.Room?.RoomNumber,
                            CheckInDate: booking.CheckInDate,
                            CheckOutDate: booking.CheckOutDate,
                            Nights: nights,
                            GuestsCount: booking.GuestsCount,
                            TotalPrice: booking.TotalPrice,
                            PaymentMethod: booking.PaymentMethod ?? "SSLCommerz",
                            PaymentStatus: "Paid",
                            SpecialRequests: booking.SpecialRequests,
                            BookingUrl: $"{GetFrontendBaseUrl()}/bookings/{booking.Id}"
                        ));
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to send booking confirmation email for booking {BookingId}", booking.Id);
                }
            }

            if (!string.IsNullOrWhiteSpace(booking.UserId))
            {
                await _notificationDispatcher.DispatchToUserAsync(
                    booking.UserId,
                    new NotificationDispatchRequest(
                        Title: $"Booking Confirmed: {confNumber}",
                        Message: $"Your reservation for {booking.Room?.Name ?? "Room"} ({booking.CheckInDate:MMM d} – {booking.CheckOutDate:MMM d, yyyy}) is confirmed.",
                        Type: "booking",
                        Link: $"/bookings/{booking.Id}"
                    ),
                    NotificationCategory.BookingUpdates,
                    saveToDatabase: true);
            }

            await _notificationDispatcher.DispatchToStaffAsync(
                new NotificationDispatchRequest(
                    Title: $"New Confirmed Booking: {confNumber}",
                    Message: $"{booking.GuestName} confirmed {booking.Room?.Name ?? "Room"} for ৳{booking.TotalPrice:N0} ({booking.CheckInDate:MMM d} – {booking.CheckOutDate:MMM d}).",
                    Type: "booking",
                    Link: "/pms/reservations"
                ),
                targetRole: Roles.FrontDeskManager,
                saveToDatabase: true);
        }

        private async Task RecordBookingFinancePaymentAsync(Booking booking, string paymentMethod, string referenceId)
        {
            var alreadyLogged = await _dbContext.FinanceTransactions
                .AnyAsync(ft => ft.ReferenceType == "Booking" && ft.ReferenceId == referenceId && ft.Type == "Income");

            if (!alreadyLogged)
            {
                _dbContext.FolioPayments.Add(new FolioPayment
                {
                    BookingId = booking.Id,
                    TransactionType = "Payment",
                    PaymentMethod = paymentMethod,
                    Amount = booking.TotalPrice,
                    ReferenceNumber = referenceId,
                    Notes = "Paid via SSLCommerz online payment gateway",
                    PaidAt = DateTime.UtcNow,
                    CreatedAt = DateTime.UtcNow
                });

                _dbContext.FinanceTransactions.Add(new FinanceTransaction
                {
                    Type = "Income",
                    Category = "RoomBooking",
                    Title = $"Room Booking VEL-{booking.Id.ToString()[..8].ToUpperInvariant()} — {booking.GuestName}",
                    Description = $"Online payment for Room #{booking.Room?.RoomNumber ?? 0} ({booking.CheckInDate:MMM d} – {booking.CheckOutDate:MMM d})",
                    Amount = booking.TotalPrice,
                    PaymentMethod = paymentMethod,
                    ReferenceType = "Booking",
                    ReferenceId = referenceId,
                    RecordedByUserId = booking.UserId,
                    TransactionDate = DateTime.UtcNow,
                    CreatedAt = DateTime.UtcNow
                });

                await _dbContext.SaveChangesAsync();
            }
        }

        // =========================================================
        // SSLCOMMERZ SUCCESS CALLBACK (BROWSER REDIRECT)
        // =========================================================
        [HttpPost("sslcommerz/success")]
        [AllowAnonymous]
        public async Task<IActionResult> SslCommerzSuccess([FromForm] IFormCollection form)
        {
            var tranId = form["tran_id"].ToString();
            var valId = form["val_id"].ToString();
            var bankTranId = form["bank_tran_id"].ToString();
            var cardType = form["card_type"].ToString();
            var amount = form["amount"].ToString();

            _logger.LogInformation("SSLCommerz success callback received for tran_id: {TranId}, val_id: {ValId}", tranId, valId);

            // 1. Handle in-room dining spendings or order payment
            if (tranId.StartsWith("SPEND_", StringComparison.OrdinalIgnoreCase) || tranId.StartsWith("ORDER_", StringComparison.OrdinalIgnoreCase))
            {
                var validationRes = await _sslCommerzService.ValidatePaymentAsync(valId);
                var isValidationOk = string.Equals(validationRes.Status, "VALID", StringComparison.OrdinalIgnoreCase) ||
                                     string.Equals(validationRes.Status, "VALIDATED", StringComparison.OrdinalIgnoreCase);

                if (!isValidationOk)
                {
                    _logger.LogWarning("SSLCommerz validation failed for order/spendings val_id: {ValId}", valId);
                    return Redirect($"{GetFrontendBaseUrl()}/profile?payment=validation_failed");
                }

                var parts = tranId.Split('_');
                var paymentMethodStr = string.IsNullOrWhiteSpace(cardType) ? "SSLCommerz" : $"SSLCommerz ({cardType})";

                if (tranId.StartsWith("ORDER_", StringComparison.OrdinalIgnoreCase) && parts.Length >= 2 && Guid.TryParse(parts[1], out var singleOrderId))
                {
                    var order = await _dbContext.RoomServiceOrders.FirstOrDefaultAsync(o => o.Id == singleOrderId);
                    if (order != null)
                    {
                        var wasPaid = string.Equals(order.PaymentStatus, "Paid", StringComparison.OrdinalIgnoreCase);
                        order.PaymentStatus = "Paid";
                        order.PaymentMethod = paymentMethodStr;
                        if (!wasPaid)
                        {
                            _dbContext.FinanceTransactions.Add(new FinanceTransaction
                            {
                                Type = "Income",
                                Category = "RoomService",
                                Title = $"Dining Order #{order.OrderNumber}",
                                Description = $"SSLCommerz payment for {order.OrderCategory} ({order.Destination})",
                                Amount = order.TotalAmount,
                                PaymentMethod = paymentMethodStr,
                                ReferenceType = "RoomServiceOrder",
                                ReferenceId = order.Id.ToString(),
                                TransactionDate = DateTime.UtcNow,
                                CreatedAt = DateTime.UtcNow
                            });
                        }
                        await _dbContext.SaveChangesAsync();

                        await _auditService.LogAsync(
                            action: "OrderPaymentSuccess",
                            category: "RoomService",
                            entityName: "RoomServiceOrder",
                            entityId: order.Id.ToString(),
                            details: $"Guest paid ৳{order.TotalAmount:N0} for food order #{order.OrderNumber} via SSLCommerz (ValId: {valId})",
                            newValues: new { order.TotalAmount, order.PaymentStatus, valId }
                        );
                    }
                    return Redirect($"{GetFrontendBaseUrl()}/profile?payment=order_success");
                }

                if (tranId.StartsWith("SPEND_", StringComparison.OrdinalIgnoreCase) && parts.Length >= 2 && Guid.TryParse(parts[1], out var targetBookingId))
                {
                    var unpaidQuery = _dbContext.RoomServiceOrders
                        .Where(o => o.BookingId == targetBookingId && o.PaymentStatus != "Paid" && o.Status != "Cancelled");

                    if (parts.Length >= 3)
                    {
                        var catCode = parts[2];
                        if (!string.Equals(catCode, "ALL", StringComparison.OrdinalIgnoreCase) && !Guid.TryParse(catCode, out _))
                        {
                            unpaidQuery = unpaidQuery.Where(o => o.OrderCategory.Replace(" ", "").ToLower() == catCode.ToLower() || o.OrderCategory.ToLower() == catCode.ToLower());
                        }
                    }

                    var unpaidOrders = await unpaidQuery.ToListAsync();

                    foreach (var o in unpaidOrders)
                    {
                        o.PaymentStatus = "Paid";
                        o.PaymentMethod = paymentMethodStr;
                        _dbContext.FinanceTransactions.Add(new FinanceTransaction
                        {
                            Type = "Income",
                            Category = "RoomService",
                            Title = $"Dining Order #{o.OrderNumber}",
                            Description = $"SSLCommerz payment for {o.OrderCategory} ({o.Destination})",
                            Amount = o.TotalAmount,
                            PaymentMethod = paymentMethodStr,
                            ReferenceType = "RoomServiceOrder",
                            ReferenceId = o.Id.ToString(),
                            TransactionDate = DateTime.UtcNow,
                            CreatedAt = DateTime.UtcNow
                        });
                    }

                    await _dbContext.SaveChangesAsync();

                    await _auditService.LogAsync(
                        action: "SpendingsPaymentSuccess",
                        category: "RoomService",
                        entityName: "RoomServiceOrders",
                        entityId: targetBookingId.ToString(),
                        details: $"Guest settled {unpaidOrders.Count} incidental/food orders via SSLCommerz (ValId: {valId})",
                        newValues: new { Count = unpaidOrders.Count, Total = unpaidOrders.Sum(o => o.TotalAmount), valId }
                    );

                    return Redirect($"{GetFrontendBaseUrl()}/profile?payment=spendings_success");
                }

                return Redirect($"{GetFrontendBaseUrl()}/profile?payment=spendings_success");
            }

            if (!Guid.TryParse(tranId, out var bookingId))
            {
                _logger.LogWarning("Invalid tran_id received: {TranId}", tranId);
                return Redirect($"{GetFrontendBaseUrl()}/rooms?error=invalid_transaction");
            }

            var booking = await _dbContext.Bookings
                .Include(b => b.Room)
                .FirstOrDefaultAsync(b => b.Id == bookingId);

            if (booking is null)
            {
                _logger.LogWarning("Booking not found for tran_id: {TranId}", tranId);
                return Redirect($"{GetFrontendBaseUrl()}/rooms?error=booking_not_found");
            }

            // Check if 15-minute payment window has expired
            var now = DateTime.UtcNow;
            if (booking.PaymentExpiresAt.HasValue && booking.PaymentExpiresAt.Value < now && booking.Status == BookingStatus.PendingPayment)
            {
                _logger.LogWarning("Payment received after 15-minute lock expiration for booking {BookingId}", booking.Id);
                booking.Status = BookingStatus.Cancelled;
                booking.UpdatedAt = now;
                await _dbContext.SaveChangesAsync();

                return Redirect($"{GetFrontendBaseUrl()}/checkout?room={booking.RoomId}&error=payment_expired");
            }

            // Validate with SSLCommerz validation API
            var validation = await _sslCommerzService.ValidatePaymentAsync(valId);

            var isValid = string.Equals(validation.Status, "VALID", StringComparison.OrdinalIgnoreCase) ||
                          string.Equals(validation.Status, "VALIDATED", StringComparison.OrdinalIgnoreCase);

            if (!isValid)
            {
                _logger.LogWarning("SSLCommerz validation failed for val_id: {ValId}, status: {Status}", valId, validation.Status);
                return Redirect($"{GetFrontendBaseUrl()}/checkout?room={booking.RoomId}&error=payment_validation_failed");
            }

            // Mark booking Paid/Confirmed without downgrading CheckedIn pay-later walk-ins
            var shouldNotify = booking.Status == BookingStatus.PendingPayment;
            var wasUnpaid = !booking.PaidAt.HasValue;
            if (booking.Status == BookingStatus.PendingPayment)
            {
                booking.Status = BookingStatus.Confirmed;
            }
            booking.PaidAt ??= DateTime.UtcNow;
            booking.BankTransactionId = string.IsNullOrWhiteSpace(bankTranId) ? valId : bankTranId;
            booking.PaymentMethod = string.IsNullOrWhiteSpace(cardType) ? "SSLCommerz" : $"SSLCommerz ({cardType})";
            booking.UpdatedAt = DateTime.UtcNow;

            await _dbContext.SaveChangesAsync();

            if (wasUnpaid)
            {
                await RecordBookingFinancePaymentAsync(booking, booking.PaymentMethod, valId);
            }

            if (shouldNotify)
            {
                await DispatchBookingConfirmedNotificationsAsync(booking);
            }

            await _auditService.LogAsync(
                action: "PaymentSuccess",
                category: "Payments",
                entityName: "Booking",
                entityId: booking.Id.ToString(),
                details: $"SSLCommerz online payment succeeded for ৳{booking.TotalPrice:N0} (ValId: {valId})",
                newValues: new { booking.TotalPrice, booking.PaymentMethod, valId, booking.Status },
                actorEmail: booking.GuestEmail,
                actorName: booking.GuestName,
                actorId: booking.UserId
            );

            _logger.LogInformation("Booking {BookingId} successfully confirmed after SSLCommerz payment.", booking.Id);

            return Redirect($"{GetFrontendBaseUrl()}/bookings/{booking.Id}?payment=success");
        }

        // =========================================================
        // SSLCOMMERZ FAIL CALLBACK
        // =========================================================
        [HttpPost("sslcommerz/fail")]
        [AllowAnonymous]
        public async Task<IActionResult> SslCommerzFail([FromForm] IFormCollection form)
        {
            var tranId = form["tran_id"].ToString();
            _logger.LogWarning("SSLCommerz payment failed for tran_id: {TranId}", tranId);

            if (tranId.StartsWith("SPEND_", StringComparison.OrdinalIgnoreCase) || tranId.StartsWith("ORDER_", StringComparison.OrdinalIgnoreCase))
            {
                return Redirect($"{GetFrontendBaseUrl()}/profile?payment=failed");
            }

            if (Guid.TryParse(tranId, out var bookingId))
            {
                var booking = await _dbContext.Bookings.FirstOrDefaultAsync(b => b.Id == bookingId);
                if (booking is not null && booking.Status == BookingStatus.PendingPayment)
                {
                    booking.Status = BookingStatus.Cancelled;
                    booking.UpdatedAt = DateTime.UtcNow;
                    await _dbContext.SaveChangesAsync();

                    await _auditService.LogAsync(
                        action: "PaymentFailed",
                        category: "Payments",
                        entityName: "Booking",
                        entityId: booking.Id.ToString(),
                        details: $"SSLCommerz online payment failed for booking {booking.Id}",
                        actorEmail: booking.GuestEmail,
                        actorName: booking.GuestName,
                        actorId: booking.UserId
                    );

                    return Redirect($"{GetFrontendBaseUrl()}/checkout?room={booking.RoomId}&error=payment_failed");
                }
            }

            return Redirect($"{GetFrontendBaseUrl()}/rooms?error=payment_failed");
        }

        // =========================================================
        // SSLCOMMERZ CANCEL CALLBACK
        // =========================================================
        [HttpPost("sslcommerz/cancel")]
        [AllowAnonymous]
        public async Task<IActionResult> SslCommerzCancel([FromForm] IFormCollection form)
        {
            var tranId = form["tran_id"].ToString();
            _logger.LogInformation("SSLCommerz payment cancelled by user for tran_id: {TranId}", tranId);

            if (tranId.StartsWith("SPEND_", StringComparison.OrdinalIgnoreCase) || tranId.StartsWith("ORDER_", StringComparison.OrdinalIgnoreCase))
            {
                return Redirect($"{GetFrontendBaseUrl()}/profile?payment=cancelled");
            }

            if (Guid.TryParse(tranId, out var bookingId))
            {
                var booking = await _dbContext.Bookings.FirstOrDefaultAsync(b => b.Id == bookingId);
                if (booking is not null && booking.Status == BookingStatus.PendingPayment)
                {
                    booking.Status = BookingStatus.Cancelled;
                    booking.UpdatedAt = DateTime.UtcNow;
                    await _dbContext.SaveChangesAsync();

                    await _auditService.LogAsync(
                        action: "PaymentCancelled",
                        category: "Payments",
                        entityName: "Booking",
                        entityId: booking.Id.ToString(),
                        details: $"SSLCommerz online payment was cancelled by guest for booking {booking.Id}",
                        actorEmail: booking.GuestEmail,
                        actorName: booking.GuestName,
                        actorId: booking.UserId
                    );

                    return Redirect($"{GetFrontendBaseUrl()}/rooms/{booking.RoomId}?status=payment_cancelled");
                }
            }

            return Redirect($"{GetFrontendBaseUrl()}/rooms?status=payment_cancelled");
        }

        // =========================================================
        // SSLCOMMERZ IPN (INSTANT PAYMENT NOTIFICATION)
        // =========================================================
        [HttpPost("sslcommerz/ipn")]
        [AllowAnonymous]
        public async Task<IActionResult> SslCommerzIpn([FromForm] IFormCollection form)
        {
            var tranId = form["tran_id"].ToString();
            var valId = form["val_id"].ToString();
            var status = form["status"].ToString();

            _logger.LogInformation("SSLCommerz IPN received for tran_id: {TranId}, status: {Status}", tranId, status);

            if (Guid.TryParse(tranId, out var bookingId))
            {
                var booking = await _dbContext.Bookings
                    .Include(b => b.Room)
                    .FirstOrDefaultAsync(b => b.Id == bookingId);
                if (booking is not null && (!booking.PaidAt.HasValue || booking.Status == BookingStatus.PendingPayment))
                {
                    var validation = await _sslCommerzService.ValidatePaymentAsync(valId);
                    if (string.Equals(validation.Status, "VALID", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(validation.Status, "VALIDATED", StringComparison.OrdinalIgnoreCase))
                    {
                        var wasPending = booking.Status == BookingStatus.PendingPayment;
                        var wasUnpaid = !booking.PaidAt.HasValue;
                        if (wasPending) booking.Status = BookingStatus.Confirmed;
                        booking.PaidAt ??= DateTime.UtcNow;
                        booking.BankTransactionId = valId;
                        booking.PaymentMethod = "SSLCommerz";
                        booking.UpdatedAt = DateTime.UtcNow;
                        await _dbContext.SaveChangesAsync();
                        if (wasUnpaid)
                        {
                            await RecordBookingFinancePaymentAsync(booking, booking.PaymentMethod, valId);
                        }
                        if (wasPending)
                        {
                            await DispatchBookingConfirmedNotificationsAsync(booking);
                        }
                    }
                }
            }

            return Ok(new { message = "IPN received." });
        }
    }
}
