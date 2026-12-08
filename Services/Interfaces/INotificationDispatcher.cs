using Hotel_Management_System_Backend_dotNet.Entities;

namespace Hotel_Management_System_Backend_dotNet.Services.Interfaces;

public enum NotificationCategory
{
    BookingUpdates,
    PromotionalOffers,
    ReviewReminders,
    SecurityAlerts,
    General
}

public sealed record NotificationDispatchRequest(
    string Title,
    string Message,
    string Type = "system",
    string? Link = null
);

public interface INotificationDispatcher
{
    Task<string> GetVapidPublicKeyAsync(CancellationToken cancellationToken = default);

    Task<(bool EmailAllowed, bool PushAllowed)> GetChannelPermissionsAsync(
        string? userId,
        NotificationCategory category,
        CancellationToken cancellationToken = default);

    Task DispatchToUserAsync(
        string userId,
        NotificationDispatchRequest request,
        NotificationCategory category = NotificationCategory.General,
        bool saveToDatabase = true,
        CancellationToken cancellationToken = default);

    Task DispatchToStaffAsync(
        NotificationDispatchRequest request,
        string targetRole = "Staff",
        bool saveToDatabase = true,
        CancellationToken cancellationToken = default);

    Task SendWebPushToUserAsync(
        string userId,
        NotificationDispatchRequest request,
        CancellationToken cancellationToken = default);

    Task BroadcastOfferToGuestsAsync(
        Offer offer,
        string? roomName,
        CancellationToken cancellationToken = default);
}
