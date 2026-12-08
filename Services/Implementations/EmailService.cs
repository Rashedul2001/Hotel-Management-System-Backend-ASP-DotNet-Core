using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;
using Hotel_Management_System_Backend_dotNet.Data.Configurations;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using Hotel_Management_System_Backend_dotNet.Templates.Emails;
using Microsoft.Extensions.Options;

namespace Hotel_Management_System_Backend_dotNet.Services.Implementations;

public sealed class EmailService : IEmailService
{
    private readonly SmtpSettings _settings;
    private readonly IHotelSettingsService _hotelSettingsService;
    private readonly ILogger<EmailService> _logger;

    public EmailService(
        IOptions<SmtpSettings> options,
        IConfiguration config,
        IHotelSettingsService hotelSettingsService,
        ILogger<EmailService> logger)
    {
        _settings = options.Value ?? new SmtpSettings();
        _hotelSettingsService = hotelSettingsService;

        // Also allow configuration from "EmailSettings" section (Gmail App Password, Brevo, Resend, etc.)
        var emailSection = config.GetSection("EmailSettings");
        if (emailSection.Exists())
        {
            if (!string.IsNullOrWhiteSpace(emailSection["SmtpServer"]))
                _settings.Server = emailSection["SmtpServer"]!;
            if (int.TryParse(emailSection["Port"], out var port))
                _settings.Port = port;
            if (!string.IsNullOrWhiteSpace(emailSection["SenderName"]))
                _settings.SenderName = emailSection["SenderName"]!;
            if (!string.IsNullOrWhiteSpace(emailSection["SenderEmail"]))
                _settings.SenderEmail = emailSection["SenderEmail"]!;
            if (!string.IsNullOrWhiteSpace(emailSection["Password"]))
                _settings.Password = emailSection["Password"]!;
            if (!string.IsNullOrWhiteSpace(emailSection["Username"]))
                _settings.Username = emailSection["Username"]!;
            else if (!string.IsNullOrWhiteSpace(emailSection["SenderEmail"]))
                _settings.Username = emailSection["SenderEmail"]!;
        }

        if (string.IsNullOrWhiteSpace(_settings.Username) && !string.IsNullOrWhiteSpace(_settings.SenderEmail))
        {
            _settings.Username = _settings.SenderEmail;
        }

        _logger = logger;
    }

    public async Task SendVerificationCodeAsync(
        string toEmail,
        string code,
        CancellationToken cancellationToken = default)
    {
        var hotel = await _hotelSettingsService.GetHotelSettingsAsync(cancellationToken);
        var htmlBody = AccountEmailTemplates.BuildVerificationCodeHtml(hotel, code);
        await SendEmailAsync(toEmail, $"Your {hotel.HotelName} Verification Code", htmlBody, cancellationToken);
    }

    public async Task SendPasswordResetCodeAsync(
        string toEmail,
        string fullName,
        string code,
        CancellationToken cancellationToken = default)
    {
        var hotel = await _hotelSettingsService.GetHotelSettingsAsync(cancellationToken);
        var htmlBody = AccountEmailTemplates.BuildPasswordResetHtml(hotel, fullName, code);
        await SendEmailAsync(toEmail, $"Reset your password - {hotel.HotelName}", htmlBody, cancellationToken);
    }

    public async Task SendContactConfirmationAsync(
        string toEmail,
        string guestName,
        string subject,
        CancellationToken cancellationToken = default)
    {
        var hotel = await _hotelSettingsService.GetHotelSettingsAsync(cancellationToken);
        var htmlBody = GuestEngagementEmailTemplates.BuildContactConfirmationHtml(hotel, guestName, subject);
        await SendEmailAsync(toEmail, $"[{hotel.HotelName}] We have received your inquiry: {subject}", htmlBody, cancellationToken);
    }

    public async Task SendContactReplyAsync(
        string toEmail,
        string guestName,
        string subject,
        string replyMessage,
        CancellationToken cancellationToken = default)
    {
        var hotel = await _hotelSettingsService.GetHotelSettingsAsync(cancellationToken);
        var htmlBody = GuestEngagementEmailTemplates.BuildContactReplyHtml(hotel, guestName, subject, replyMessage);
        await SendEmailAsync(toEmail, $"[{hotel.HotelName} Response] Re: {subject}", htmlBody, cancellationToken);
    }

    public async Task SendPromotionalOfferAsync(
        string toEmail,
        string guestName,
        OfferEmailPayload offer,
        CancellationToken cancellationToken = default)
    {
        var hotel = await _hotelSettingsService.GetHotelSettingsAsync(cancellationToken);
        var htmlBody = GuestEngagementEmailTemplates.BuildPromotionalOfferHtml(hotel, guestName, offer);
        await SendEmailAsync(toEmail, $"[{hotel.HotelName}] {offer.DiscountPercentage}% OFF — {offer.Title}", htmlBody, cancellationToken);
    }

    public async Task SendBookingConfirmationAsync(
        string toEmail,
        BookingEmailPayload booking,
        CancellationToken cancellationToken = default)
    {
        var hotel = await _hotelSettingsService.GetHotelSettingsAsync(cancellationToken);
        var htmlBody = BookingEmailTemplates.BuildBookingConfirmationHtml(hotel, booking);
        await SendEmailAsync(toEmail, $"[{hotel.HotelName}] Reservation Confirmed — {booking.ConfirmationNumber}", htmlBody, cancellationToken);
    }

    public async Task SendBookingCancellationAsync(
        string toEmail,
        BookingCancellationEmailPayload cancellation,
        CancellationToken cancellationToken = default)
    {
        var hotel = await _hotelSettingsService.GetHotelSettingsAsync(cancellationToken);
        var htmlBody = BookingEmailTemplates.BuildBookingCancellationHtml(hotel, cancellation);
        await SendEmailAsync(toEmail, $"[{hotel.HotelName}] Reservation Cancelled — {cancellation.ConfirmationNumber}", htmlBody, cancellationToken);
    }

    public async Task SendReviewReminderAsync(
        string toEmail,
        ReviewReminderEmailPayload reminder,
        CancellationToken cancellationToken = default)
    {
        var hotel = await _hotelSettingsService.GetHotelSettingsAsync(cancellationToken);
        var htmlBody = BookingEmailTemplates.BuildReviewReminderHtml(hotel, reminder);
        await SendEmailAsync(toEmail, $"[{hotel.HotelName}] Share a quick review of your stay in {reminder.RoomName}", htmlBody, cancellationToken);
    }

    public async Task SendSecurityAlertAsync(
        string toEmail,
        SecurityAlertEmailPayload alert,
        CancellationToken cancellationToken = default)
    {
        var hotel = await _hotelSettingsService.GetHotelSettingsAsync(cancellationToken);
        var (headline, htmlBody) = AccountEmailTemplates.BuildSecurityAlertHtml(hotel, alert);
        await SendEmailAsync(toEmail, $"[{hotel.HotelName} Security Alert] {headline}", htmlBody, cancellationToken);
    }

    public async Task SendWalkInWelcomeEmailAsync(
        string toEmail,
        string guestName,
        string temporaryPassword,
        string confirmationNumber,
        string loginUrl,
        CancellationToken cancellationToken = default)
    {
        var hotel = await _hotelSettingsService.GetHotelSettingsAsync(cancellationToken);
        var htmlBody = BookingEmailTemplates.BuildWalkInWelcomeHtml(
            hotel, toEmail, guestName, temporaryPassword, confirmationNumber, loginUrl);
        await SendEmailAsync(toEmail, $"Welcome to {hotel.HotelName} — Reservation #{confirmationNumber}", htmlBody, cancellationToken);
    }

    public async Task SendEmailAsync(
        string toEmail,
        string subject,
        string htmlBody,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(toEmail))
        {
            return;
        }

        // Check if real SMTP credentials are provided
        bool hasCredentials = !string.IsNullOrWhiteSpace(_settings.Username) &&
                              !string.IsNullOrWhiteSpace(_settings.Password) &&
                              !string.IsNullOrWhiteSpace(_settings.Server);

        if (!hasCredentials)
        {
            var msg = $"[EmailService] Cannot send email to '{toEmail}'. SMTP server, username, or password is not configured. Please configure 'EmailSettings' or 'SmtpSettings' in appsettings.json with valid SMTP credentials (e.g. Gmail 16-character App Password or Brevo/Resend).";
            _logger.LogError(msg);
            throw new InvalidOperationException("Email delivery is not configured. Please add valid SMTP credentials (e.g. Gmail App Password or Brevo/Resend API key) to appsettings.json.");
        }

        try
        {
            var email = new MimeMessage();
            email.From.Add(new MailboxAddress(_settings.SenderName, _settings.SenderEmail));
            email.To.Add(MailboxAddress.Parse(toEmail));
            email.Subject = subject;
            email.Body = new TextPart(MimeKit.Text.TextFormat.Html)
            {
                Text = htmlBody
            };

            using var smtp = new SmtpClient();

            var secureOption = _settings.Port == 465
                ? SecureSocketOptions.SslOnConnect
                : (_settings.Port == 587 ? SecureSocketOptions.StartTls : SecureSocketOptions.Auto);

            await smtp.ConnectAsync(_settings.Server, _settings.Port, secureOption, cancellationToken);

            var authUser = !string.IsNullOrWhiteSpace(_settings.Username) ? _settings.Username : _settings.SenderEmail;
            await smtp.AuthenticateAsync(authUser, _settings.Password, cancellationToken);

            await smtp.SendAsync(email, cancellationToken);
            await smtp.DisconnectAsync(true, cancellationToken);

            _logger.LogInformation("[EmailService] Successfully sent email to {ToEmail} with subject '{Subject}' via MailKit", toEmail, subject);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[EmailService] Failed to deliver email to {ToEmail} via MailKit: {Message}", toEmail, ex.Message);
            throw;
        }
    }
}
