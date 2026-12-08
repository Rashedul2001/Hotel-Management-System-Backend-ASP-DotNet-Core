namespace Hotel_Management_System_Backend_dotNet.Services.Interfaces;

public sealed record OfferEmailPayload(
    int OfferId,
    string Title,
    string Description,
    int DiscountPercentage,
    string? Code,
    string? RoomName,
    Guid? RoomId,
    string? Category,
    string? ImageUrl,
    DateTime? ValidUntil,
    string TargetUrl
);

public sealed record BookingEmailPayload(
    Guid BookingId,
    string ConfirmationNumber,
    string GuestName,
    string RoomName,
    string RoomCategory,
    int? RoomNumber,
    DateOnly CheckInDate,
    DateOnly CheckOutDate,
    int Nights,
    int GuestsCount,
    int TotalPrice,
    string PaymentMethod,
    string PaymentStatus,
    string? SpecialRequests,
    string BookingUrl
);

public sealed record BookingCancellationEmailPayload(
    Guid BookingId,
    string ConfirmationNumber,
    string GuestName,
    string RoomName,
    DateOnly CheckInDate,
    DateOnly CheckOutDate,
    decimal TotalPrice,
    bool IsPaid,
    decimal RefundPercentage,
    decimal RefundAmount,
    decimal CancellationFee,
    string PolicyNote,
    string BookingUrl
);

public sealed record ReviewReminderEmailPayload(
    Guid BookingId,
    string ConfirmationNumber,
    string GuestName,
    string RoomName,
    string RoomCategory,
    DateOnly CheckInDate,
    DateOnly CheckOutDate,
    string ReviewUrl
);

public enum SecurityAlertType
{
    PasswordChanged,
    EmailChanged,
    AccountDeleted
}

public sealed record SecurityAlertEmailPayload(
    string RecipientName,
    SecurityAlertType AlertType,
    string Details,
    DateTime OccurredAtUtc,
    string? OldEmail = null,
    string? NewEmail = null,
    string? ActionUrl = null
);

public interface IEmailService
{
    Task SendEmailAsync(
        string toEmail,
        string subject,
        string htmlBody,
        CancellationToken cancellationToken = default);

    Task SendVerificationCodeAsync(
        string toEmail,
        string code,
        CancellationToken cancellationToken = default);

    Task SendPasswordResetCodeAsync(
        string toEmail,
        string fullName,
        string code,
        CancellationToken cancellationToken = default);

    Task SendContactConfirmationAsync(
        string toEmail,
        string guestName,
        string subject,
        CancellationToken cancellationToken = default);

    Task SendContactReplyAsync(
        string toEmail,
        string guestName,
        string subject,
        string replyMessage,
        CancellationToken cancellationToken = default);

    Task SendPromotionalOfferAsync(
        string toEmail,
        string guestName,
        OfferEmailPayload offer,
        CancellationToken cancellationToken = default);

    Task SendBookingConfirmationAsync(
        string toEmail,
        BookingEmailPayload booking,
        CancellationToken cancellationToken = default);

    Task SendBookingCancellationAsync(
        string toEmail,
        BookingCancellationEmailPayload cancellation,
        CancellationToken cancellationToken = default);

    Task SendReviewReminderAsync(
        string toEmail,
        ReviewReminderEmailPayload reminder,
        CancellationToken cancellationToken = default);

    Task SendSecurityAlertAsync(
        string toEmail,
        SecurityAlertEmailPayload alert,
        CancellationToken cancellationToken = default);

    Task SendWalkInWelcomeEmailAsync(
        string toEmail,
        string guestName,
        string temporaryPassword,
        string confirmationNumber,
        string loginUrl,
        CancellationToken cancellationToken = default);
}
