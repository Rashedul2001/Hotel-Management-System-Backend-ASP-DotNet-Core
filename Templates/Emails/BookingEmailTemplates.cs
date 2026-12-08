using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using static Hotel_Management_System_Backend_dotNet.Templates.Emails.EmailLayoutTemplate;

namespace Hotel_Management_System_Backend_dotNet.Templates.Emails;

/// <summary>
/// Email templates for reservations, cancellations/refunds, post-stay review reminders, and walk-in guest portal welcomes.
/// </summary>
public static class BookingEmailTemplates
{
    public static string BuildBookingConfirmationHtml(HotelSettingsSnapshot hotel, BookingEmailPayload booking)
    {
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

        return Wrap(hotel, $"Booking Confirmed {booking.ConfirmationNumber}", "Reservation Confirmation", body, "#1b5e46");
    }

    public static string BuildBookingCancellationHtml(
        HotelSettingsSnapshot hotel,
        BookingCancellationEmailPayload cancellation)
    {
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

        return Wrap(hotel, $"Reservation Cancelled {cancellation.ConfirmationNumber}", "Cancellation & Refund Notice", body, "#dc2626");
    }

    public static string BuildReviewReminderHtml(HotelSettingsSnapshot hotel, ReviewReminderEmailPayload reminder)
    {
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

        return Wrap(hotel, $"Share Your Stay Experience - {hotel.HotelName}", "Guest Experience & Feedback", body, "#d97706");
    }

    public static string BuildWalkInWelcomeHtml(
        HotelSettingsSnapshot hotel,
        string toEmail,
        string guestName,
        string temporaryPassword,
        string confirmationNumber,
        string loginUrl)
    {
        var safeName = Encode(guestName);
        var safeEmail = Encode(toEmail);
        var safePassword = Encode(temporaryPassword);
        var safeConf = Encode(confirmationNumber);
        var safeUrl = Encode(loginUrl);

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

        return Wrap(hotel, "Guest Portal", $"Welcome to {hotel.HotelName} (#{safeConf})", body, "#0f172a");
    }
}
