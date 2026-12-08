using System.Net;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;

namespace Hotel_Management_System_Backend_dotNet.Templates.Emails;

/// <summary>
/// Shared HTML shell for all Hotel Velora transactional and promotional emails.
/// Modify this file to customize global email branding, colors, Navbar "V" logo lockup, or footer layout.
/// </summary>
public static class EmailLayoutTemplate
{
    public static string Encode(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);

    public static string Wrap(
        HotelSettingsSnapshot hotel,
        string pageTitle,
        string headerSubtitle,
        string bodyHtml,
        string accentColor = "#1b5e46")
    {
        var hotelName = string.IsNullOrWhiteSpace(hotel.HotelName) ? "Hotel Velora" : hotel.HotelName;
        var address = string.IsNullOrWhiteSpace(hotel.Address)
            ? "Sobujbag, Savar Bus Stand, Savar, Dhaka, Bangladesh"
            : hotel.Address;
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
}
