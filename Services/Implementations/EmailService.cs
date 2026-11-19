using System.Net;
using System.Net.Mail;
using Hotel_Management_System_Backend_dotNet.Data.Configurations;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using Microsoft.Extensions.Options;

namespace Hotel_Management_System_Backend_dotNet.Services.Implementations;

public sealed class EmailService : IEmailService
{
    private readonly SmtpSettings _settings;
    private readonly ILogger<EmailService> _logger;

    public EmailService(
        IOptions<SmtpSettings> options,
        ILogger<EmailService> logger)
    {
        _settings = options.Value ?? new SmtpSettings();
        _logger = logger;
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
            _logger.LogInformation(
                "[EmailService (Dev Mode)] Email to {ToEmail} skipped SMTP delivery. Subject: {Subject}\nBody snippet: {Snippet}",
                toEmail,
                subject,
                htmlBody.Length > 180 ? htmlBody[..180] + "..." : htmlBody);
            return;
        }

        try
        {
            using var mailMessage = new MailMessage
            {
                From = new MailAddress(_settings.SenderEmail, _settings.SenderName),
                Subject = subject,
                Body = htmlBody,
                IsBodyHtml = true
            };

            mailMessage.To.Add(toEmail);

            using var smtpClient = new SmtpClient(_settings.Server, _settings.Port)
            {
                Credentials = new NetworkCredential(_settings.Username, _settings.Password),
                EnableSsl = _settings.EnableSsl,
                Timeout = 10000 // 10 seconds
            };

            await smtpClient.SendMailAsync(mailMessage, cancellationToken);
            _logger.LogInformation("[EmailService] Successfully sent email to {ToEmail} with subject '{Subject}'", toEmail, subject);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[EmailService] Failed to deliver email to {ToEmail} via SMTP: {Message}", toEmail, ex.Message);
        }
    }

    public Task SendContactConfirmationAsync(
        string toEmail,
        string guestName,
        string subject,
        CancellationToken cancellationToken = default)
    {
        var htmlBody = $@"
<!DOCTYPE html>
<html>
<head>
  <meta charset=""utf-8"">
  <title>Inquiry Received - Hotel Velora</title>
  <style>
    body {{ font-family: 'Helvetica Neue', Arial, sans-serif; background-color: #f8fafc; color: #1e293b; margin: 0; padding: 24px; }}
    .card {{ max-width: 580px; margin: 0 auto; background: #ffffff; border-radius: 16px; border: 1px solid #e2e8f0; overflow: hidden; box-shadow: 0 4px 12px rgba(0,0,0,0.05); }}
    .header {{ background: #0f172a; color: #ffffff; padding: 32px 28px; text-align: center; }}
    .header h1 {{ margin: 0; font-size: 24px; font-weight: 700; letter-spacing: -0.5px; }}
    .header p {{ margin: 6px 0 0; font-size: 13px; color: #cbd5e1; text-transform: uppercase; letter-spacing: 2px; }}
    .content {{ padding: 32px 28px; font-size: 14px; line-height: 1.6; color: #334155; }}
    .tagline {{ font-weight: 600; color: #0f172a; font-size: 16px; margin-bottom: 12px; }}
    .inquiry-box {{ background: #f1f5f9; border-radius: 12px; padding: 16px; margin: 20px 0; border-left: 4px solid #3b82f6; }}
    .footer {{ background: #f8fafc; border-top: 1px solid #e2e8f0; padding: 20px 28px; font-size: 12px; text-align: center; color: #64748b; }}
  </style>
</head>
<body>
  <div class=""card"">
    <div class=""header"">
      <h1>Hotel Velora & Suites</h1>
      <p>Luxury Sanctuary & Hospitality</p>
    </div>
    <div class=""content"">
      <p class=""tagline"">Dear {guestName},</p>
      <p>Thank you for reaching out to Hotel Velora. We have received your inquiry and our concierge team is reviewing the details.</p>
      <div class=""inquiry-box"">
        <strong>Subject:</strong> {subject}<br>
        <strong>Status:</strong> Under Concierge Review
      </div>
      <p>A member of our team will respond to your message shortly. For urgent reservation or front desk needs, our team is available 24/7 at +880 1700-000000.</p>
      <p style=""margin-top: 24px;"">Warm regards,<br><strong>Hotel Velora Concierge Team</strong></p>
    </div>
    <div class=""footer"">
      Sobujbag, Savar Bus Stand, Savar, Dhaka, Bangladesh<br>
      © 2026 Hotel Velora & Suites. All rights reserved.
    </div>
  </div>
</body>
</html>";

        return SendEmailAsync(toEmail, $"[Hotel Velora] We have received your inquiry: {subject}", htmlBody, cancellationToken);
    }

    public Task SendContactReplyAsync(
        string toEmail,
        string guestName,
        string subject,
        string replyMessage,
        CancellationToken cancellationToken = default)
    {
        var htmlBody = $@"
<!DOCTYPE html>
<html>
<head>
  <meta charset=""utf-8"">
  <title>Response to your inquiry - Hotel Velora</title>
  <style>
    body {{ font-family: 'Helvetica Neue', Arial, sans-serif; background-color: #f8fafc; color: #1e293b; margin: 0; padding: 24px; }}
    .card {{ max-width: 580px; margin: 0 auto; background: #ffffff; border-radius: 16px; border: 1px solid #e2e8f0; overflow: hidden; box-shadow: 0 4px 12px rgba(0,0,0,0.05); }}
    .header {{ background: #0f172a; color: #ffffff; padding: 32px 28px; text-align: center; }}
    .header h1 {{ margin: 0; font-size: 24px; font-weight: 700; letter-spacing: -0.5px; }}
    .header p {{ margin: 6px 0 0; font-size: 13px; color: #cbd5e1; text-transform: uppercase; letter-spacing: 2px; }}
    .content {{ padding: 32px 28px; font-size: 14px; line-height: 1.6; color: #334155; }}
    .tagline {{ font-weight: 600; color: #0f172a; font-size: 16px; margin-bottom: 12px; }}
    .reply-box {{ background: #eff6ff; border-radius: 12px; padding: 20px; margin: 20px 0; border-left: 4px solid #2563eb; color: #1e3a8a; font-size: 14.5px; }}
    .inquiry-meta {{ font-size: 12px; color: #64748b; margin-bottom: 8px; }}
    .footer {{ background: #f8fafc; border-top: 1px solid #e2e8f0; padding: 20px 28px; font-size: 12px; text-align: center; color: #64748b; }}
  </style>
</head>
<body>
  <div class=""card"">
    <div class=""header"">
      <h1>Hotel Velora & Suites</h1>
      <p>Luxury Sanctuary & Hospitality</p>
    </div>
    <div class=""content"">
      <p class=""tagline"">Dear {guestName},</p>
      <p class=""inquiry-meta"">In response to your inquiry regarding <strong>&ldquo;{subject}&rdquo;</strong>:</p>
      <div class=""reply-box"">
        {replyMessage.Replace("\n", "<br>")}
      </div>
      <p>If you have any further questions or if we can assist you with upcoming reservations, dining, or transfers, please feel free to reply directly to this email or visit our front desk.</p>
      <p style=""margin-top: 24px;"">Warmest regards,<br><strong>Hotel Velora Concierge & Management</strong></p>
    </div>
    <div class=""footer"">
      Sobujbag, Savar Bus Stand, Savar, Dhaka, Bangladesh<br>
      © 2026 Hotel Velora & Suites. All rights reserved.
    </div>
  </div>
</body>
</html>";

        return SendEmailAsync(toEmail, $"[Hotel Velora Response] Re: {subject}", htmlBody, cancellationToken);
    }
}
