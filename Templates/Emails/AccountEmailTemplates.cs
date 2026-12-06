using Hotel_Management_System_Backend_dotNet.Common.Time;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using static Hotel_Management_System_Backend_dotNet.Templates.Emails.EmailLayoutTemplate;

namespace Hotel_Management_System_Backend_dotNet.Templates.Emails;

/// <summary>
/// Email templates for account verification, password recovery, and security alerts.
/// </summary>
public static class AccountEmailTemplates
{
    public static string BuildVerificationCodeHtml(HotelSettingsSnapshot hotel, string code)
    {
        var body = $@"
<div style=""text-align:center;"">
  <h2 style=""font-size:20px;color:#0f172a;margin:0 0 8px;"">Verify Your Email Address</h2>
  <p style=""font-size:14px;color:#475569;margin:0;"">Please use the 6-digit verification code below to confirm your email address:</p>
  <div style=""background:#f0fdf4;border:1.5px solid #86efac;border-radius:14px;padding:18px 28px;margin:24px auto;display:inline-block;"">
    <div style=""font-family:monospace;font-size:32px;font-weight:700;letter-spacing:8px;color:#0f766e;margin:0;"">{Encode(code)}</div>
  </div>
  <p style=""font-size:13px;color:#64748b;line-height:1.5;margin:0;"">This code expires in 10 minutes. If you did not request this verification, you can safely ignore this email.</p>
</div>";

        return Wrap(hotel, $"Verification Code - {hotel.HotelName}", "Account Security & Verification", body);
    }

    public static string BuildPasswordResetHtml(HotelSettingsSnapshot hotel, string fullName, string code)
    {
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

        return Wrap(hotel, $"Reset Your Password - {hotel.HotelName}", "Account Recovery", body);
    }

    public static (string Headline, string HtmlBody) BuildSecurityAlertHtml(
        HotelSettingsSnapshot hotel,
        SecurityAlertEmailPayload alert)
    {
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

        return (headline, Wrap(hotel, badgeText, "Account Security Alert", body, "#dc2626"));
    }
}
