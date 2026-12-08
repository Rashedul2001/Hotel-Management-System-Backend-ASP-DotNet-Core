using System.Globalization;
using System.Text.RegularExpressions;

namespace Hotel_Management_System_Backend_dotNet.Common.Time;

public static partial class BdTimeHelper
{
    private static readonly TimeSpan BdOffset = TimeSpan.FromHours(6);

    [GeneratedRegex(@"\b([01]?\d|2[0-3]):([0-5]\d)\b(?!\s*(?:AM|PM))", RegexOptions.IgnoreCase)]
    private static partial Regex Time24Regex();

    public static DateTime ToBdTime(DateTime utcTime)
    {
        var utc = utcTime.Kind == DateTimeKind.Utc
            ? utcTime
            : DateTime.SpecifyKind(utcTime, DateTimeKind.Utc);
        return utc.Add(BdOffset);
    }

    public static DateTime NowBd() => DateTime.UtcNow.Add(BdOffset);

    public static string FormatBdTime(DateTime utcTime) =>
        ToBdTime(utcTime).ToString("h:mm tt", CultureInfo.InvariantCulture);

    public static string FormatBdDateTime(DateTime utcTime) =>
        $"{ToBdTime(utcTime):MMM d, yyyy h:mm tt} BDT";

    public static string FormatBdShortDateTime(DateTime utcTime) =>
        $"{ToBdTime(utcTime):MMM dd, h:mm tt}";

    public static string FormatFutureBdTime(TimeSpan offsetFromNow) =>
        DateTime.UtcNow.Add(offsetFromNow).Add(BdOffset).ToString("h:mm tt", CultureInfo.InvariantCulture);

    public static string NormalizeToBdAmPm(string? raw, string fallback = "2:00 PM")
    {
        if (string.IsNullOrWhiteSpace(raw)) return fallback;

        var trimmed = raw.Trim();
        var replaced = Time24Regex().Replace(trimmed, match =>
        {
            if (!int.TryParse(match.Groups[1].Value, out var hour24))
                return match.Value;
            var minute = match.Groups[2].Value;
            var period = hour24 >= 12 ? "PM" : "AM";
            var hour12 = hour24 % 12 == 0 ? 12 : hour24 % 12;
            return $"{hour12}:{minute} {period}";
        });

        return replaced;
    }
}
