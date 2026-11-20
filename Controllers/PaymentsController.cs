using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.Entities;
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
        ILogger<PaymentsController> logger) : ControllerBase
    {
        private readonly ApplicationDbContext _dbContext = dbContext;
        private readonly ISSLCommerzService _sslCommerzService = sslCommerzService;
        private readonly IConfiguration _configuration = configuration;
        private readonly IAuditService _auditService = auditService;
        private readonly ILogger<PaymentsController> _logger = logger;

        private string GetFrontendBaseUrl()
        {
            return _configuration["Frontend:BaseUrl"] ?? "http://localhost:3000";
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

            // Mark booking as Confirmed
            booking.Status = BookingStatus.Confirmed;
            booking.PaidAt = DateTime.UtcNow;
            booking.BankTransactionId = string.IsNullOrWhiteSpace(bankTranId) ? valId : bankTranId;
            booking.PaymentMethod = string.IsNullOrWhiteSpace(cardType) ? "SSLCommerz" : $"SSLCommerz ({cardType})";
            booking.UpdatedAt = DateTime.UtcNow;

            await _dbContext.SaveChangesAsync();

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
                var booking = await _dbContext.Bookings.FirstOrDefaultAsync(b => b.Id == bookingId);
                if (booking is not null && booking.Status == BookingStatus.PendingPayment)
                {
                    var validation = await _sslCommerzService.ValidatePaymentAsync(valId);
                    if (string.Equals(validation.Status, "VALID", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(validation.Status, "VALIDATED", StringComparison.OrdinalIgnoreCase))
                    {
                        booking.Status = BookingStatus.Confirmed;
                        booking.PaidAt = DateTime.UtcNow;
                        booking.BankTransactionId = valId;
                        booking.PaymentMethod = "SSLCommerz";
                        booking.UpdatedAt = DateTime.UtcNow;
                        await _dbContext.SaveChangesAsync();
                    }
                }
            }

            return Ok(new { message = "IPN received." });
        }
    }
}
