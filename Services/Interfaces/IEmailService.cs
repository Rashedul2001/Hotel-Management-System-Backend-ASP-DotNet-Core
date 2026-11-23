namespace Hotel_Management_System_Backend_dotNet.Services.Interfaces;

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
}
