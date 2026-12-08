using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using static Hotel_Management_System_Backend_dotNet.Templates.Emails.EmailLayoutTemplate;

namespace Hotel_Management_System_Backend_dotNet.Templates.Emails;

/// <summary>
/// Email templates for guest contact confirmations, concierge replies, and promotional offer campaigns.
/// </summary>
public static class GuestEngagementEmailTemplates
{
    public static string BuildContactConfirmationHtml(
        HotelSettingsSnapshot hotel,
        string guestName,
        string subject)
    {
        var body = $@"
<p style=""font-weight:600;color:#0f172a;font-size:16px;margin:0 0 12px;"">Dear {Encode(guestName)},</p>
<p style=""margin:0 0 16px;"">Thank you for reaching out to {Encode(hotel.HotelName)}. We have received your inquiry and our concierge team is reviewing the details.</p>
<div style=""background:#f1f5f9;border-radius:12px;padding:16px;margin:20px 0;border-left:4px solid #3b82f6;"">
  <strong>Subject:</strong> {Encode(subject)}<br>
  <strong>Status:</strong> Under Concierge Review
</div>
<p style=""margin:0 0 16px;"">A member of our team will respond to your message shortly. For urgent reservation or front desk needs, our team is available 24/7 at {Encode(hotel.Phone)} or {Encode(hotel.Email)}.</p>
<p style=""margin:24px 0 0;"">Warm regards,<br><strong>{Encode(hotel.HotelName)} Concierge Team</strong></p>";

        return Wrap(hotel, $"Inquiry Received - {hotel.HotelName}", hotel.Tagline, body, "#2563eb");
    }

    public static string BuildContactReplyHtml(
        HotelSettingsSnapshot hotel,
        string guestName,
        string subject,
        string replyMessage)
    {
        var body = $@"
<p style=""font-weight:600;color:#0f172a;font-size:16px;margin:0 0 12px;"">Dear {Encode(guestName)},</p>
<p style=""font-size:12px;color:#64748b;margin:0 0 8px;"">In response to your inquiry regarding <strong>&ldquo;{Encode(subject)}&rdquo;</strong>:</p>
<div style=""background:#eff6ff;border-radius:12px;padding:20px;margin:20px 0;border-left:4px solid #2563eb;color:#1e3a8a;font-size:14.5px;"">
  {Encode(replyMessage).Replace("\n", "<br>")}
</div>
<p style=""margin:0 0 16px;"">If you have any further questions or if we can assist you with upcoming reservations, dining, or transfers, please feel free to reply directly to this email or contact us at {Encode(hotel.Phone)}.</p>
<p style=""margin:24px 0 0;"">Warmest regards,<br><strong>{Encode(hotel.HotelName)} Concierge &amp; Management</strong></p>";

        return Wrap(hotel, $"Response to your inquiry - {hotel.HotelName}", hotel.Tagline, body, "#2563eb");
    }

    public static string BuildPromotionalOfferHtml(
        HotelSettingsSnapshot hotel,
        string guestName,
        OfferEmailPayload offer)
    {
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

        return Wrap(hotel, $"Special Offer: {offer.Title}", "Exclusive Guest Offer", body, "#b45309");
    }
}
