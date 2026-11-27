using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Services.Background;

public class ReviewReminderWorker(
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    ILogger<ReviewReminderWorker> logger) : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory = scopeFactory;
    private readonly IConfiguration _configuration = configuration;
    private readonly ILogger<ReviewReminderWorker> _logger = logger;

    private static readonly TimeSpan CheckInterval = TimeSpan.FromMinutes(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Post-checkout review reminder worker started.");

        // Allow app startup to settle
        await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessPendingReviewRemindersAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while sending post-checkout review reminders.");
            }

            await Task.Delay(CheckInterval, stoppingToken);
        }
    }

    private async Task ProcessPendingReviewRemindersAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var emailService = scope.ServiceProvider.GetRequiredService<IEmailService>();
        var dispatcher = scope.ServiceProvider.GetRequiredService<INotificationDispatcher>();

        var cutoff = DateTime.UtcNow.AddDays(-1);
        // Limit backlog to bookings checked out within the last 14 days so old mock seeded bookings aren't mass-emailed
        var earliestEligible = DateTime.UtcNow.AddDays(-14);

        var dueBookings = await dbContext.Bookings
            .Include(b => b.Room)
            .Where(b => b.Status == BookingStatus.Completed &&
                        b.CheckedOutAt.HasValue &&
                        b.CheckedOutAt.Value <= cutoff &&
                        b.CheckedOutAt.Value >= earliestEligible &&
                        !b.ReviewReminderSentAt.HasValue)
            .OrderBy(b => b.CheckedOutAt)
            .Take(25)
            .ToListAsync(cancellationToken);

        if (dueBookings.Count == 0) return;

        var frontendBase = (_configuration["Frontend:BaseUrl"] ?? "http://localhost:3000").TrimEnd('/');
        var bookingIds = dueBookings.Select(b => b.Id).ToList();
        var reviewedBookingIds = await dbContext.Reviews
            .Where(r => r.BookingId.HasValue && bookingIds.Contains(r.BookingId.Value))
            .Select(r => r.BookingId!.Value)
            .ToListAsync(cancellationToken);

        foreach (var booking in dueBookings)
        {
            booking.ReviewReminderSentAt = DateTime.UtcNow;

            if (reviewedBookingIds.Contains(booking.Id))
            {
                continue;
            }

            var (emailAllowed, pushAllowed) = await dispatcher.GetChannelPermissionsAsync(
                booking.UserId,
                NotificationCategory.ReviewReminders,
                cancellationToken);

            var confirmationNumber = $"VEL-{booking.Id.ToString()[..8].ToUpperInvariant()}";
            var reviewPath = $"/bookings?tab=past&reviewBookingId={booking.Id}";
            var reviewUrl = $"{frontendBase}{reviewPath}";

            if (emailAllowed && !string.IsNullOrWhiteSpace(booking.GuestEmail))
            {
                try
                {
                    await emailService.SendReviewReminderAsync(
                        booking.GuestEmail,
                        new ReviewReminderEmailPayload(
                            BookingId: booking.Id,
                            ConfirmationNumber: confirmationNumber,
                            GuestName: booking.GuestName,
                            RoomName: booking.Room?.Name ?? "Hotel Velora Suite",
                            RoomCategory: booking.Room?.Category ?? "Luxury",
                            CheckInDate: booking.CheckInDate,
                            CheckOutDate: booking.CheckOutDate,
                            ReviewUrl: reviewUrl
                        ),
                        cancellationToken);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to send post-checkout review email for booking {BookingId}", booking.Id);
                }
            }

            if (!string.IsNullOrWhiteSpace(booking.UserId))
            {
                await dispatcher.DispatchToUserAsync(
                    booking.UserId,
                    new NotificationDispatchRequest(
                        Title: "How Was Your Stay at Hotel Velora?",
                        Message: $"Thank you for staying in {booking.Room?.Name ?? "our hotel"} ({confirmationNumber}). Tap to share a quick rating & review!",
                        Type: "booking",
                        Link: reviewPath
                    ),
                    NotificationCategory.ReviewReminders,
                    saveToDatabase: true,
                    cancellationToken: cancellationToken);
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
