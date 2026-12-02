using System.Net;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;
using Hotel_Management_System_Backend_dotNet.Common.Time;
using Hotel_Management_System_Backend_dotNet.Data.Configurations;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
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

    private static string Encode(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);

    private static string BuildVeloraEmailHtml(
        HotelSettingsSnapshot hotel,
        string pageTitle,
        string headerSubtitle,
        string bodyHtml,
        string accentColor = "#1b5e46")
    {
        var hotelName = string.IsNullOrWhiteSpace(hotel.HotelName) ? "Hotel Velora" : hotel.HotelName;
        var address = string.IsNullOrWhiteSpace(hotel.Address) ? "Sobujbag, Savar Bus Stand, Savar, Dhaka, Bangladesh" : hotel.Address;
        var phone = string.IsNullOrWhiteSpace(hotel.Phone) ? "+880 1700-000000" : hotel.Phone;
        var email = string.IsNullOrWhiteSpace(hotel.Email) ? "concierge@hotelvelora.com" : hotel.Email;

        return $@"<!DOCTYPE html>
<html lang=""en"">
<head>
  <meta charset=""utf-8"">
  <meta name=""viewport"" content=""width=device-width, initial-scale=1.0"">
  <title>{Encode(pageTitle)}</title>
</head>
<body style=""margin:0;padding:28px 16px;background-color:#f4f5f7;font-family:-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,Helvetica,Arial,sans-serif;color:#0f172a;"">
  <table role=""presentation"" width=""100%"" cellspacing=""0"" cellpadding=""0"" border=""0"">
    <tr>
      <td align=""center"">
        <table role=""presentation"" width=""100%"" cellspacing=""0"" cellpadding=""0"" border=""0"" style=""max-width:600px;background:#ffffff;border-radius:18px;border:1px solid #e2e8f0;overflow:hidden;box-shadow:0 8px 28px rgba(15,23,42,0.08);"">
          <tr>
            <td style=""background:linear-gradient(135deg,#0f172a 0%,#1e293b 100%);padding:26px 28px;text-align:center;border-bottom:3px solid {accentColor};"">
              <table role=""presentation"" cellspacing=""0"" cellpadding=""0"" border=""0"" align=""center"" style=""margin:0 auto;"">
                <tr>
                  <td style=""width:42px;height:42px;border-radius:12px;background:#1b5e46;color:#f8fafc;font-family:Georgia,'Times New Roman',serif;font-size:21px;font-weight:700;text-align:center;vertical-align:middle;line-height:42px;box-shadow:0 2px 8px rgba(0,0,0,0.25);"">
                    V
                  </td>
                  <td style=""padding-left:12px;text-align:left;vertical-align:middle;"">
                    <div style=""font-family:Georgia,'Times New Roman',serif;font-size:22px;font-weight:600;letter-spacing:-0.4px;color:#ffffff;line-height:1.1;"">{Encode(hotelName)}</div>
                    <div style=""margin-top:3px;font-size:10px;color:#cbd5e1;text-transform:uppercase;letter-spacing:2.2px;"">{Encode(headerSubtitle)}</div>
                  </td>
                </tr>
              </table>
            </td>
          </tr>
          <tr>
            <td style=""padding:32px 28px;font-size:14px;line-height:1.65;color:#334155;"">
              {bodyHtml}
            </td>
          </tr>
          <tr>
            <td style=""background:#f8fafc;border-top:1px solid #e2e8f0;padding:20px 28px;text-align:center;font-size:12px;color:#64748b;line-height:1.6;"">
              <strong style=""color:#0f172a;"">{Encode(hotelName)}</strong><br>
              {Encode(address)}<br>
              24/7 Concierge: {Encode(phone)} &middot; {Encode(email)}<br>
              &copy; {DateTime.UtcNow.Year} {Encode(hotelName)}
            </td>
          </tr>
        </table>
      </td>
    </tr>
  </table>
</body>
</html>";
    }

    public async Task SendVerificationCodeAsync(
        string toEmail,
        string code,
        CancellationToken cancellationToken = default)
    {
        var hotel = await _hotelSettingsService.GetHotelSettingsAsync(cancellationToken);
        var body = $@"
<div style=""text-align:center;"">
  <h2 style=""font-size:20px;color:#0f172a;margin:0 0 8px;"">Verify Your Email Address</h2>
  <p style=""font-size:14px;color:#475569;margin:0;"">Please use the 6-digit verification code below to confirm your email address:</p>
  <div style=""background:#f0fdf4;border:1.5px solid #86efac;border-radius:14px;padding:18px 28px;margin:24px auto;display:inline-block;"">
    <div style=""font-family:monospace;font-size:32px;font-weight:700;letter-spacing:8px;color:#0f766e;margin:0;"">{Encode(code)}</div>
  </div>
  <p style=""font-size:13px;color:#64748b;line-height:1.5;margin:0;"">This code expires in 10 minutes. If you did not request this verification, you can safely ignore this email.</p>
</div>";

        var htmlBody = BuildVeloraEmailHtml(hotel, $"Verification Code - {hotel.HotelName}", "Account Security & Verification", body);
        await SendEmailAsync(toEmail, $"Your {hotel.HotelName} Verification Code", htmlBody, cancellationToken);
    }

    public async Task SendPasswordResetCodeAsync(
        string toEmail,
        string fullName,
        string code,
        CancellationToken cancellationToken = default)
    {
        var hotel = await _hotelSettingsService.GetHotelSettingsAsync(cancellationToken);
        var safeName = Encode(string.IsNullOrWhiteSpace(fullName) ? "Guest" : fullName);
        var body = $@"
<div style=""text-align:center;"">
  <h2 style=""font-size:20px;color:#0f172a;margin:0 0 8px;"">Password Reset Verification</h2>
  <p style=""font-size:14px;color:#475569;margin:0 0 12px;"">Hello {safeName}, please enter the 6-digit reset code below in your profile to set a new password:</p>
  <div style=""background:#f0fdf4;border:1.5px solid #86efac;border-radius:14px;padding:18px 28px;margin:20px auto;display:inline-block;"">
    <div style=""font-family:monospace;font-size:32px;font-weight:700;letter-spacing:8px;color:#0f766e;margin:0;"">{Encode(code)}</div>
  </div>
  <p style=""font-size:13px;color:#64748b;line-height:1.5;margin:0;"">This code expires in 15 minutes. If you did not request a password reset, please contact us at {Encode(hotel.Phone)} or {Encode(hotel.Email)}.</p>
</div>";

        var htmlBody = BuildVeloraEmailHtml(hotel, $"Reset Your Password - {hotel.HotelName}", "Account Recovery", body);
        await SendEmailAsync(toEmail, $"Reset your password - {hotel.HotelName}", htmlBody, cancellationToken);
    }

    public async Task SendContactConfirmationAsync(
        string toEmail,
        string guestName,
        string subject,
        CancellationToken cancellationToken = default)
    {
        var hotel = await _hotelSettingsService.GetHotelSettingsAsync(cancellationToken);
        var body = $@"
<p style=""font-weight:600;color:#0f172a;font-size:16px;margin:0 0 12px;"">Dear {Encode(guestName)},</p>
<p style=""margin:0 0 16px;"">Thank you for reaching out to {Encode(hotel.HotelName)}. We have received your inquiry and our concierge team is reviewing the details.</p>
<div style=""background:#f1f5f9;border-radius:12px;padding:16px;margin:20px 0;border-left:4px solid #3b82f6;"">
  <strong>Subject:</strong> {Encode(subject)}<br>
  <strong>Status:</strong> Under Concierge Review
</div>
<p style=""margin:0 0 16px;"">A member of our team will respond to your message shortly. For urgent reservation or front desk needs, our team is available 24/7 at {Encode(hotel.Phone)} or {Encode(hotel.Email)}.</p>
<p style=""margin:24px 0 0;"">Warm regards,<br><strong>{Encode(hotel.HotelName)} Concierge Team</strong></p>";

        var htmlBody = BuildVeloraEmailHtml(hotel, $"Inquiry Received - {hotel.HotelName}", hotel.Tagline, body, "#2563eb");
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
        var body = $@"
<p style=""font-weight:600;color:#0f172a;font-size:16px;margin:0 0 12px;"">Dear {Encode(guestName)},</p>
<p style=""font-size:12px;color:#64748b;margin:0 0 8px;"">In response to your inquiry regarding <strong>&ldquo;{Encode(subject)}&rdquo;</strong>:</p>
<div style=""background:#eff6ff;border-radius:12px;padding:20px;margin:20px 0;border-left:4px solid #2563eb;color:#1e3a8a;font-size:14.5px;"">
  {Encode(replyMessage).Replace("\n", "<br>")}
</div>
<p style=""margin:0 0 16px;"">If you have any further questions or if we can assist you with upcoming reservations, dining, or transfers, please feel free to reply directly to this email or contact us at {Encode(hotel.Phone)}.</p>
<p style=""margin:24px 0 0;"">Warmest regards,<br><strong>{Encode(hotel.HotelName)} Concierge &amp; Management</strong></p>";

        var htmlBody = BuildVeloraEmailHtml(hotel, $"Response to your inquiry - {hotel.HotelName}", hotel.Tagline, body, "#2563eb");
        await SendEmailAsync(toEmail, $"[{hotel.HotelName} Response] Re: {subject}", htmlBody, cancellationToken);
    }

    public async Task SendPromotionalOfferAsync(
        string toEmail,
        string guestName,
        OfferEmailPayload offer,
        CancellationToken cancellationToken = default)
    {
        var hotel = await _hotelSettingsService.GetHotelSettingsAsync(cancellationToken);
        var scopeLabel = !string.IsNullOrWhiteSpace(offer.RoomName)
            ? $"Room Exclusive: {offer.RoomName}"
            : !string.IsNullOrWhiteSpace(offer.Category)
                ? $"{offer.Category} Collection"
                : "Property-Wide Exclusive";

        var validUntilLine = offer.ValidUntil.HasValue
            ? $"<p style=\"margin:6px 0 0;font-size:12px;color:#475569;\"><strong>Valid Until:</strong> {offer.ValidUntil.Value:MMMM d, yyyy}</p>"
            : string.Empty;

        var codeBadge = !string.IsNullOrWhiteSpace(offer.Code)
            ? $@"<div style=""margin:16px 0;padding:12px 16px;background:#fef3c7;border:1px dashed #d97706;border-radius:10px;text-align:center;"">
                   <span style=""font-size:11px;text-transform:uppercase;letter-spacing:1.2px;color:#92400e;display:block;"">Offer Code</span>
                   <strong style=""font-family:monospace;font-size:18px;letter-spacing:2px;color:#78350f;"">{Encode(offer.Code)}</strong>
                 </div>"
            : string.Empty;

        var imageBanner = !string.IsNullOrWhiteSpace(offer.ImageUrl)
            ? $@"<div style=""margin:-32px -28px 24px -28px;position:relative;"">
                   <img src=""{Encode(offer.ImageUrl)}"" alt=""{Encode(offer.Title)}"" style=""width:100%;max-height:240px;object-fit:cover;display:block;"" />
                 </div>"
            : string.Empty;

        var body = $@"
{imageBanner}
<div style=""display:inline-block;background:#fef2f2;color:#b91c1c;border:1px solid #fecaca;border-radius:999px;padding:4px 12px;font-size:12px;font-weight:700;margin-bottom:12px;"">
  {offer.DiscountPercentage}% OFF &middot; {Encode(scopeLabel)}
</div>
<h2 style=""margin:0 0 10px;font-size:22px;color:#0f172a;line-height:1.3;"">{Encode(offer.Title)}</h2>
<p style=""margin:0 0 14px;color:#334155;"">Dear {Encode(string.IsNullOrWhiteSpace(guestName) ? "Valued Guest" : guestName)},</p>
<p style=""margin:0 0 18px;color:#475569;"">{Encode(string.IsNullOrWhiteSpace(offer.Description) ? $"Enjoy special member savings on your next luxury escape at {hotel.HotelName}." : offer.Description)}</p>
<div style=""background:#f8fafc;border:1px solid #e2e8f0;border-radius:12px;padding:16px;margin:18px 0;"">
  <p style=""margin:0;font-size:13px;color:#0f172a;""><strong>Eligible Stay:</strong> {Encode(scopeLabel)}</p>
  <p style=""margin:6px 0 0;font-size:13px;color:#0f766e;""><strong>Member Privilege:</strong> {offer.DiscountPercentage}% instant savings applied automatically at checkout</p>
  {validUntilLine}
</div>
{codeBadge}
<div style=""text-align:center;margin:26px 0 10px;"">
  <a href=""{Encode(offer.TargetUrl)}"" style=""display:inline-block;background:#0f766e;color:#ffffff;text-decoration:none;font-weight:700;font-size:14px;padding:14px 28px;border-radius:12px;"">
    Explore &amp; Book This Offer &rarr;
  </a>
</div>
<p style=""margin:18px 0 0;font-size:12px;color:#64748b;text-align:center;"">You received this invitation because promotional offer alerts are enabled in your profile preferences.</p>";

        var htmlBody = BuildVeloraEmailHtml(hotel, $"Special Offer: {offer.Title}", "Exclusive Guest Offer", body, "#b45309");
        await SendEmailAsync(toEmail, $"[{hotel.HotelName}] {offer.DiscountPercentage}% OFF — {offer.Title}", htmlBody, cancellationToken);
    }

    public async Task SendBookingConfirmationAsync(
        string toEmail,
        BookingEmailPayload booking,
        CancellationToken cancellationToken = default)
    {
        var hotel = await _hotelSettingsService.GetHotelSettingsAsync(cancellationToken);
        var roomLabel = booking.RoomNumber.HasValue
            ? $"{booking.RoomName} (Room #{booking.RoomNumber})"
            : booking.RoomName;

        var requestsHtml = !string.IsNullOrWhiteSpace(booking.SpecialRequests)
            ? $@"<tr>
                   <td style=""padding:8px 0;color:#64748b;border-top:1px solid #e2e8f0;"">Special Requests</td>
                   <td style=""padding:8px 0;text-align:right;color:#0f172a;font-weight:600;border-top:1px solid #e2e8f0;"">{Encode(booking.SpecialRequests)}</td>
                 </tr>"
            : string.Empty;

        var body = $@"
<div style=""display:inline-block;background:#ecfdf5;color:#047857;border:1px solid #a7f3d0;border-radius:999px;padding:5px 14px;font-size:12px;font-weight:700;margin-bottom:14px;"">
  &#10003; Reservation Confirmed
</div>
<h2 style=""margin:0 0 8px;font-size:22px;color:#0f172a;"">Your Stay Is Confirmed!</h2>
<p style=""margin:0 0 18px;color:#475569;"">Dear {Encode(booking.GuestName)}, thank you for choosing {Encode(hotel.HotelName)}. We are delighted to confirm your upcoming reservation.</p>

<div style=""background:#f8fafc;border:1px solid #e2e8f0;border-radius:14px;padding:18px 20px;margin:20px 0;"">
  <div style=""display:flex;justify-content:space-between;align-items:center;margin-bottom:14px;padding-bottom:12px;border-bottom:1px solid #e2e8f0;"">
    <div>
      <div style=""font-size:11px;text-transform:uppercase;letter-spacing:1.4px;color:#64748b;"">Confirmation Number</div>
      <div style=""font-family:monospace;font-size:18px;font-weight:700;color:#0f766e;"">{Encode(booking.ConfirmationNumber)}</div>
    </div>
  </div>
  <table role=""presentation"" width=""100%"" cellspacing=""0"" cellpadding=""0"" style=""font-size:13px;"">
    <tr>
      <td style=""padding:8px 0;color:#64748b;"">Accommodation</td>
      <td style=""padding:8px 0;text-align:right;color:#0f172a;font-weight:600;"">{Encode(roomLabel)} ({Encode(booking.RoomCategory)})</td>
    </tr>
    <tr>
      <td style=""padding:8px 0;color:#64748b;border-top:1px solid #e2e8f0;"">Check-In</td>
      <td style=""padding:8px 0;text-align:right;color:#0f172a;font-weight:600;border-top:1px solid #e2e8f0;"">{booking.CheckInDate:ddd, MMM d, yyyy} (from {Encode(hotel.CheckInTime)})</td>
    </tr>
    <tr>
      <td style=""padding:8px 0;color:#64748b;border-top:1px solid #e2e8f0;"">Check-Out</td>
      <td style=""padding:8px 0;text-align:right;color:#0f172a;font-weight:600;border-top:1px solid #e2e8f0;"">{booking.CheckOutDate:ddd, MMM d, yyyy} (before {Encode(hotel.CheckOutTime)})</td>
    </tr>
    <tr>
      <td style=""padding:8px 0;color:#64748b;border-top:1px solid #e2e8f0;"">Duration &amp; Guests</td>
      <td style=""padding:8px 0;text-align:right;color:#0f172a;font-weight:600;border-top:1px solid #e2e8f0;"">{booking.Nights} night(s) &middot; {booking.GuestsCount} guest(s)</td>
    </tr>
    <tr>
      <td style=""padding:8px 0;color:#64748b;border-top:1px solid #e2e8f0;"">Payment</td>
      <td style=""padding:8px 0;text-align:right;color:#0f172a;font-weight:600;border-top:1px solid #e2e8f0;"">{Encode(booking.PaymentStatus)} via {Encode(booking.PaymentMethod)}</td>
    </tr>
    {requestsHtml}
    <tr>
      <td style=""padding:12px 0 0;color:#0f172a;font-weight:700;font-size:15px;border-top:2px solid #cbd5e1;"">Total Amount</td>
      <td style=""padding:12px 0 0;text-align:right;color:#0f766e;font-weight:800;font-size:17px;border-top:2px solid #cbd5e1;"">&#2547;{booking.TotalPrice:N0}</td>
    </tr>
  </table>
</div>

<div style=""text-align:center;margin:26px 0 10px;"">
  <a href=""{Encode(booking.BookingUrl)}"" style=""display:inline-block;background:#0f172a;color:#ffffff;text-decoration:none;font-weight:700;font-size:14px;padding:13px 26px;border-radius:12px;"">
    View Reservation Details &rarr;
  </a>
</div>
<p style=""margin:20px 0 0;color:#475569;"">We look forward to welcoming you soon,<br><strong>{Encode(hotel.HotelName)} Front Desk &amp; Concierge</strong></p>";

        var htmlBody = BuildVeloraEmailHtml(hotel, $"Booking Confirmed {booking.ConfirmationNumber}", "Reservation Confirmation", body, "#1b5e46");
        await SendEmailAsync(toEmail, $"[{hotel.HotelName}] Reservation Confirmed — {booking.ConfirmationNumber}", htmlBody, cancellationToken);
    }

    public async Task SendBookingCancellationAsync(
        string toEmail,
        BookingCancellationEmailPayload cancellation,
        CancellationToken cancellationToken = default)
    {
        var hotel = await _hotelSettingsService.GetHotelSettingsAsync(cancellationToken);
        var refundBoxStyle = cancellation.IsPaid && cancellation.RefundAmount > 0
            ? "background:#ecfdf5;border:1px solid #a7f3d0;color:#065f46;"
            : "background:#fff7ed;border:1px solid #fed7aa;color:#9a3412;";

        var body = $@"
<div style=""display:inline-block;background:#fef2f2;color:#b91c1c;border:1px solid #fecaca;border-radius:999px;padding:5px 14px;font-size:12px;font-weight:700;margin-bottom:14px;"">
  Reservation Cancelled
</div>
<h2 style=""margin:0 0 8px;font-size:22px;color:#0f172a;"">Cancellation &amp; Refund Summary</h2>
<p style=""margin:0 0 18px;color:#475569;"">Dear {Encode(cancellation.GuestName)}, this is to confirm that your reservation <strong>{Encode(cancellation.ConfirmationNumber)}</strong> has been cancelled.</p>

<div style=""background:#f8fafc;border:1px solid #e2e8f0;border-radius:14px;padding:18px 20px;margin:18px 0;"">
  <table role=""presentation"" width=""100%"" cellspacing=""0"" cellpadding=""0"" style=""font-size:13px;"">
    <tr>
      <td style=""padding:7px 0;color:#64748b;"">Confirmation #</td>
      <td style=""padding:7px 0;text-align:right;font-family:monospace;font-weight:700;color:#0f172a;"">{Encode(cancellation.ConfirmationNumber)}</td>
    </tr>
    <tr>
      <td style=""padding:7px 0;color:#64748b;border-top:1px solid #e2e8f0;"">Room</td>
      <td style=""padding:7px 0;text-align:right;font-weight:600;color:#0f172a;border-top:1px solid #e2e8f0;"">{Encode(cancellation.RoomName)}</td>
    </tr>
    <tr>
      <td style=""padding:7px 0;color:#64748b;border-top:1px solid #e2e8f0;"">Scheduled Dates</td>
      <td style=""padding:7px 0;text-align:right;font-weight:600;color:#0f172a;border-top:1px solid #e2e8f0;"">{cancellation.CheckInDate:MMM d, yyyy} &ndash; {cancellation.CheckOutDate:MMM d, yyyy}</td>
    </tr>
    <tr>
      <td style=""padding:7px 0;color:#64748b;border-top:1px solid #e2e8f0;"">Original Booking Amount</td>
      <td style=""padding:7px 0;text-align:right;font-weight:600;color:#0f172a;border-top:1px solid #e2e8f0;"">&#2547;{cancellation.TotalPrice:N0}</td>
    </tr>
    <tr>
      <td style=""padding:7px 0;color:#64748b;border-top:1px solid #e2e8f0;"">Cancellation Fee</td>
      <td style=""padding:7px 0;text-align:right;font-weight:600;color:#0f172a;border-top:1px solid #e2e8f0;"">&#2547;{cancellation.CancellationFee:N0}</td>
    </tr>
    <tr>
      <td style=""padding:10px 0 0;font-weight:700;font-size:15px;color:#0f172a;border-top:2px solid #cbd5e1;"">Approved Refund ({cancellation.RefundPercentage:N0}%)</td>
      <td style=""padding:10px 0 0;text-align:right;font-weight:800;font-size:17px;color:#047857;border-top:2px solid #cbd5e1;"">&#2547;{cancellation.RefundAmount:N0}</td>
    </tr>
  </table>
</div>

<div style=""{refundBoxStyle}border-radius:12px;padding:14px 16px;margin:18px 0;font-size:13px;"">
  <strong>Refund Policy Details:</strong><br>
  {Encode(cancellation.PolicyNote)}
  {(cancellation.IsPaid && cancellation.RefundAmount > 0 ? "<br><br>Refunds are returned to your original payment method within 5–7 business days." : string.Empty)}
</div>

<div style=""text-align:center;margin:24px 0 10px;"">
  <a href=""{Encode(cancellation.BookingUrl)}"" style=""display:inline-block;background:#0f172a;color:#ffffff;text-decoration:none;font-weight:700;font-size:14px;padding:12px 24px;border-radius:12px;"">
    View Booking Details &rarr;
  </a>
</div>
<p style=""margin:20px 0 0;color:#475569;"">We hope to welcome you on a future trip,<br><strong>{Encode(hotel.HotelName)} Reservations Team</strong></p>";

        var htmlBody = BuildVeloraEmailHtml(hotel, $"Reservation Cancelled {cancellation.ConfirmationNumber}", "Cancellation & Refund Notice", body, "#dc2626");
        await SendEmailAsync(toEmail, $"[{hotel.HotelName}] Reservation Cancelled — {cancellation.ConfirmationNumber}", htmlBody, cancellationToken);
    }

    public async Task SendReviewReminderAsync(
        string toEmail,
        ReviewReminderEmailPayload reminder,
        CancellationToken cancellationToken = default)
    {
        var hotel = await _hotelSettingsService.GetHotelSettingsAsync(cancellationToken);
        var body = $@"
<div style=""text-align:center;margin-bottom:18px;"">
  <div style=""font-size:24px;letter-spacing:4px;color:#f59e0b;margin-bottom:8px;"">&#9733; &#9733; &#9733; &#9733; &#9733;</div>
  <h2 style=""margin:0 0 8px;font-size:22px;color:#0f172a;"">How Was Your Stay With Us?</h2>
  <p style=""margin:0;color:#64748b;font-size:13px;"">Reservation {Encode(reminder.ConfirmationNumber)} &middot; {Encode(reminder.RoomName)}</p>
</div>

<p style=""margin:0 0 14px;"">Dear {Encode(reminder.GuestName)},</p>
<p style=""margin:0 0 16px;"">Thank you for staying in our <strong>{Encode(reminder.RoomName)}</strong> ({Encode(reminder.RoomCategory)}) from {reminder.CheckInDate:MMM d, yyyy} to {reminder.CheckOutDate:MMM d, yyyy}. We truly hope you had a restful and memorable experience.</p>
<p style=""margin:0 0 22px;"">Your feedback takes less than a minute and helps us deliver even better hospitality for your next visit.</p>

<div style=""text-align:center;margin:26px 0;"">
  <a href=""{Encode(reminder.ReviewUrl)}"" style=""display:inline-block;background:#0f766e;color:#ffffff;text-decoration:none;font-weight:700;font-size:14px;padding:14px 28px;border-radius:12px;"">
    Rate &amp; Review Your Stay &rarr;
  </a>
</div>
<p style=""margin:20px 0 0;color:#475569;"">With warm gratitude,<br><strong>{Encode(hotel.HotelName)} Guest Relations</strong></p>";

        var htmlBody = BuildVeloraEmailHtml(hotel, $"Share Your Stay Experience - {hotel.HotelName}", "Guest Experience & Feedback", body, "#d97706");
        await SendEmailAsync(toEmail, $"[{hotel.HotelName}] Share a quick review of your stay in {reminder.RoomName}", htmlBody, cancellationToken);
    }

    public async Task SendSecurityAlertAsync(
        string toEmail,
        SecurityAlertEmailPayload alert,
        CancellationToken cancellationToken = default)
    {
        var hotel = await _hotelSettingsService.GetHotelSettingsAsync(cancellationToken);
        var (badgeText, headline) = alert.AlertType switch
        {
            SecurityAlertType.PasswordChanged => ("Security Alert: Password Updated", "Your Account Password Was Changed"),
            SecurityAlertType.EmailChanged => ("Security Alert: Email Updated", "Your Account Email Address Was Changed"),
            SecurityAlertType.AccountDeleted => ("Security Alert: Account Deleted", $"Your {hotel.HotelName} Account Was Deleted"),
            _ => ("Security Alert", "Account Security Update")
        };

        var extraEmailRows = string.Empty;
        if (!string.IsNullOrWhiteSpace(alert.OldEmail) || !string.IsNullOrWhiteSpace(alert.NewEmail))
        {
            extraEmailRows = $@"
    <tr>
      <td style=""padding:7px 0;color:#64748b;border-top:1px solid #e2e8f0;"">Previous Email</td>
      <td style=""padding:7px 0;text-align:right;font-weight:600;color:#0f172a;border-top:1px solid #e2e8f0;"">{Encode(alert.OldEmail ?? "—")}</td>
    </tr>
    <tr>
      <td style=""padding:7px 0;color:#64748b;border-top:1px solid #e2e8f0;"">New Email</td>
      <td style=""padding:7px 0;text-align:right;font-weight:600;color:#0f172a;border-top:1px solid #e2e8f0;"">{Encode(alert.NewEmail ?? "—")}</td>
    </tr>";
        }

        var actionButton = !string.IsNullOrWhiteSpace(alert.ActionUrl)
            ? $@"<div style=""text-align:center;margin:22px 0 8px;"">
                   <a href=""{Encode(alert.ActionUrl)}"" style=""display:inline-block;background:#0f172a;color:#ffffff;text-decoration:none;font-weight:700;font-size:13px;padding:12px 22px;border-radius:10px;"">
                     Review Account Security &rarr;
                   </a>
                 </div>"
            : string.Empty;

        var body = $@"
<div style=""display:inline-block;background:#fef2f2;color:#b91c1c;border:1px solid #fecaca;border-radius:999px;padding:5px 14px;font-size:12px;font-weight:700;margin-bottom:14px;"">
  &#128274; {Encode(badgeText)}
</div>
<h2 style=""margin:0 0 10px;font-size:21px;color:#0f172a;"">{Encode(headline)}</h2>
<p style=""margin:0 0 16px;"">Dear {Encode(string.IsNullOrWhiteSpace(alert.RecipientName) ? "Guest" : alert.RecipientName)},</p>
<p style=""margin:0 0 18px;"">{Encode(alert.Details)}</p>

<div style=""background:#f8fafc;border:1px solid #e2e8f0;border-radius:12px;padding:16px 18px;margin:18px 0;"">
  <table role=""presentation"" width=""100%"" cellspacing=""0"" cellpadding=""0"" style=""font-size:13px;"">
    <tr>
      <td style=""padding:7px 0;color:#64748b;"">Security Event</td>
      <td style=""padding:7px 0;text-align:right;font-weight:600;color:#0f172a;"">{Encode(headline)}</td>
    </tr>
    <tr>
      <td style=""padding:7px 0;color:#64748b;border-top:1px solid #e2e8f0;"">Date &amp; Time (BDT)</td>
      <td style=""padding:7px 0;text-align:right;font-family:monospace;color:#0f172a;border-top:1px solid #e2e8f0;"">{BdTimeHelper.FormatBdDateTime(alert.OccurredAtUtc)}</td>
    </tr>
    {extraEmailRows}
  </table>
</div>

<div style=""background:#fff1f2;border:1px solid #fecdd3;border-radius:12px;padding:14px 16px;font-size:13px;color:#881337;"">
  <strong>Did not recognize this activity?</strong><br>
  If you did not initiate this change, please contact {Encode(hotel.HotelName)} Security &amp; Front Desk immediately at {Encode(hotel.Phone)} or {Encode(hotel.Email)}.
</div>
{actionButton}";

        var htmlBody = BuildVeloraEmailHtml(hotel, badgeText, "Account Security Alert", body, "#dc2626");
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
        var safeName = WebUtility.HtmlEncode(guestName);
        var safeEmail = WebUtility.HtmlEncode(toEmail);
        var safePassword = WebUtility.HtmlEncode(temporaryPassword);
        var safeConf = WebUtility.HtmlEncode(confirmationNumber);
        var safeUrl = WebUtility.HtmlEncode(loginUrl);

        var body = $@"
<p style=""margin:0 0 14px;"">Dear <strong>{safeName}</strong>,</p>
<p style=""margin:0 0 14px;"">Welcome to <strong>{Encode(hotel.HotelName)}</strong>! A guest portal account has been created for your reservation <strong>#{safeConf}</strong> so you can view your booking details, check your folio, and settle any remaining balance online.</p>
<div style=""background:#f8fafc;border:1px solid #e2e8f0;border-radius:12px;padding:16px 18px;margin:16px 0;"">
  <div style=""font-size:13px;color:#475569;margin-bottom:6px;""><strong>Portal Login Credentials</strong></div>
  <div style=""font-size:14px;color:#0f172a;margin-bottom:4px;"">Email: <strong>{safeEmail}</strong></div>
  <div style=""font-size:14px;color:#0f172a;"">Temporary Password: <code style=""background:#e2e8f0;padding:2px 6px;border-radius:4px;"">{safePassword}</code></div>
</div>
<p style=""margin:0 0 18px;font-size:13px;color:#64748b;"">For your security, please sign in and update your password from your Profile settings.</p>
<p style=""margin:0;""><a href=""{safeUrl}"" style=""display:inline-block;background:#0f172a;color:#ffffff;text-decoration:none;font-weight:600;padding:12px 20px;border-radius:10px;"">Sign In to Your Guest Portal</a></p>";

        var htmlBody = BuildVeloraEmailHtml(hotel, "Guest Portal", $"Welcome to {hotel.HotelName} (#{safeConf})", body, "#0f172a");
        await SendEmailAsync(toEmail, $"Welcome to {hotel.HotelName} — Reservation #{safeConf}", htmlBody, cancellationToken);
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
}
