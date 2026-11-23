using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;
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
        IConfiguration config,
        ILogger<EmailService> logger)
    {
        _settings = options.Value ?? new SmtpSettings();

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
        var htmlBody = $@"
<!DOCTYPE html>
<html>
<head>
  <meta charset=""utf-8"">
  <title>Verification Code - Hotel Velora</title>
  <style>
    body {{ font-family: -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, Helvetica, Arial, sans-serif; background-color: #f8fafc; color: #0f172a; margin: 0; padding: 32px 16px; }}
    .card {{ max-width: 520px; margin: 0 auto; background: #ffffff; border-radius: 16px; border: 1px solid #e2e8f0; overflow: hidden; box-shadow: 0 4px 16px rgba(0,0,0,0.06); }}
    .header {{ background: #0f172a; color: #ffffff; padding: 28px 24px; text-align: center; }}
    .header h1 {{ margin: 0; font-size: 22px; font-weight: 700; letter-spacing: -0.5px; }}
    .header p {{ margin: 4px 0 0; font-size: 11px; color: #94a3b8; text-transform: uppercase; letter-spacing: 2px; }}
    .content {{ padding: 32px 28px; text-align: center; }}
    .code-box {{ background: #f0fdf4; border: 1.5px solid #86efac; border-radius: 12px; padding: 18px 24px; margin: 24px 0; display: inline-block; }}
    .code {{ font-family: monospace; font-size: 32px; font-weight: 700; letter-spacing: 8px; color: #0f766e; margin: 0; }}
    .note {{ font-size: 13px; color: #64748b; line-height: 1.5; margin-top: 16px; }}
    .footer {{ background: #f8fafc; border-top: 1px solid #e2e8f0; padding: 16px; font-size: 11px; text-align: center; color: #94a3b8; }}
  </style>
</head>
<body>
  <div class=""card"">
    <div class=""header"">
      <h1>Hotel Velora & Suites</h1>
      <p>Account Security & Verification</p>
    </div>
    <div class=""content"">
      <h2 style=""font-size: 18px; color: #0f172a; margin: 0 0 8px;"">Verify Your Email Address</h2>
      <p style=""font-size: 14px; color: #475569; margin: 0;"">Please use the 6-digit verification code below to verify your email address:</p>
      
      <div class=""code-box"">
        <div class=""code"">{code}</div>
      </div>
      
      <p class=""note"">This code expires in 10 minutes. If you did not request this verification, you can safely ignore this email.</p>
    </div>
    <div class=""footer"">
      Sobujbag, Savar Bus Stand, Savar, Dhaka, Bangladesh<br>
      © 2026 Hotel Velora & Suites. All rights reserved.
    </div>
  </div>
</body>
</html>";

        await SendEmailAsync(toEmail, "Your Hotel Velora Verification Code", htmlBody, cancellationToken);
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

            // Choose SecureSocketOptions based on port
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
