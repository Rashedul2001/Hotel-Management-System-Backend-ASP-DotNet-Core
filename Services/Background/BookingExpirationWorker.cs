using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Services.Background
{
    public class BookingExpirationWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<BookingExpirationWorker> logger) : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory = scopeFactory;
        private readonly ILogger<BookingExpirationWorker> _logger = logger;

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("Booking expiration background worker started.");

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await CheckAndExpireBookingsAsync(stoppingToken);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error occurred while expiring timed-out bookings.");
                }

                await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
            }
        }

        private async Task CheckAndExpireBookingsAsync(CancellationToken cancellationToken)
        {
            using var scope = _scopeFactory.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var loyaltyService = scope.ServiceProvider.GetRequiredService<ILoyaltyService>();

            var now = DateTime.UtcNow;

            var expiredBookings = await dbContext.Bookings
                .Where(b => b.Status == BookingStatus.PendingPayment &&
                            b.PaymentExpiresAt.HasValue &&
                            b.PaymentExpiresAt.Value <= now)
                .ToListAsync(cancellationToken);

            if (expiredBookings.Count > 0)
            {
                foreach (var booking in expiredBookings)
                {
                    booking.Status = BookingStatus.Cancelled;
                    booking.UpdatedAt = now;
                }

                foreach (var booking in expiredBookings.Where(b => b.PointsRedeemed > 0))
                {
                    try
                    {
                        await loyaltyService.RefundPointsForBookingAsync(
                            booking,
                            "Pending payment expired",
                            null,
                            cancellationToken);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Failed to refund redeemed loyalty points for expired booking {BookingId}", booking.Id);
                    }
                }

                await dbContext.SaveChangesAsync(cancellationToken);
                _logger.LogInformation("Cancelled {Count} expired pending bookings.", expiredBookings.Count);
            }
        }
    }
}
