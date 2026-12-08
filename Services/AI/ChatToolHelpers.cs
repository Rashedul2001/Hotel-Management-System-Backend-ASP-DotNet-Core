using System.Text.Json;
using Hotel_Management_System_Backend_dotNet.Common.Bookings;
using Hotel_Management_System_Backend_dotNet.Common.Time;
using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.DTOs.AI;
using Hotel_Management_System_Backend_dotNet.Entities;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Services.AI;

public sealed class StagedActionDraft
{
    public string ActionTitle { get; set; } = string.Empty;
    public string ImpactSummary { get; set; } = string.Empty;
    public List<ChatActionDetailItem> Details { get; set; } = [];
    public bool IsDestructive { get; set; }
}

public sealed class ToolRunResult
{
    public bool Ok { get; set; }
    public string? ErrorMessage { get; set; }
    public object? Payload { get; set; }
    public StagedActionDraft? StagedDraft { get; set; }
    public List<ChatLinkSuggestion> Links { get; set; } = [];

    public static ToolRunResult Success(object? payload, List<ChatLinkSuggestion>? links = null) => new()
    {
        Ok = true,
        Payload = payload,
        Links = links ?? []
    };

    public static ToolRunResult Fail(string error, List<ChatLinkSuggestion>? links = null) => new()
    {
        Ok = false,
        ErrorMessage = error,
        Links = links ?? []
    };

    public static ToolRunResult Stage(StagedActionDraft draft, List<ChatLinkSuggestion>? links = null) => new()
    {
        Ok = true,
        StagedDraft = draft,
        Links = links ?? []
    };
}

public static class ChatToolArgs
{
    public static string? GetString(JsonElement args, string key)
    {
        if (args.ValueKind != JsonValueKind.Object || !args.TryGetProperty(key, out var el)) return null;
        return el.ValueKind switch
        {
            JsonValueKind.String => el.GetString()?.Trim(),
            JsonValueKind.Number => el.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => null
        };
    }

    public static int? GetInt(JsonElement args, string key)
    {
        if (args.ValueKind != JsonValueKind.Object || !args.TryGetProperty(key, out var el)) return null;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out var v)) return v;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetDecimal(out var dec)) return (int)dec;
        if (el.ValueKind == JsonValueKind.String && int.TryParse(el.GetString(), out var p)) return p;
        return null;
    }

    public static decimal? GetDecimal(JsonElement args, string key)
    {
        if (args.ValueKind != JsonValueKind.Object || !args.TryGetProperty(key, out var el)) return null;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetDecimal(out var v)) return v;
        if (el.ValueKind == JsonValueKind.String && decimal.TryParse(el.GetString(), out var p)) return p;
        return null;
    }

    public static bool? GetBool(JsonElement args, string key)
    {
        if (args.ValueKind != JsonValueKind.Object || !args.TryGetProperty(key, out var el)) return null;
        if (el.ValueKind == JsonValueKind.True) return true;
        if (el.ValueKind == JsonValueKind.False) return false;
        if (el.ValueKind == JsonValueKind.String && bool.TryParse(el.GetString(), out var b)) return b;
        return null;
    }

    public static bool TryParseDateOnly(string? raw, out DateOnly date)
    {
        date = default;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        if (DateOnly.TryParse(raw.Trim(), out date)) return true;
        if (DateTime.TryParse(raw.Trim(), out var dt))
        {
            date = DateOnly.FromDateTime(dt);
            return true;
        }
        return false;
    }

    public static string ConfirmationCode(Guid bookingId) =>
        $"VEL-{bookingId.ToString()[..8].ToUpperInvariant()}";

    public static async Task<Booking?> ResolveBookingAsync(
        ApplicationDbContext db,
        string? bookingIdOrConfirmation,
        bool includeFolioAndRoom = true,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(bookingIdOrConfirmation)) return null;
        var key = bookingIdOrConfirmation.Trim();

        IQueryable<Booking> query = db.Bookings;
        if (includeFolioAndRoom)
        {
            query = query
                .Include(b => b.Room)
                .Include(b => b.FolioCharges)
                .Include(b => b.FolioPayments);
        }

        if (Guid.TryParse(key, out var bookingGuid))
        {
            return await query.FirstOrDefaultAsync(b => b.Id == bookingGuid, cancellationToken);
        }

        var normalized = key.ToUpperInvariant();
        if (normalized.StartsWith("VEL-"))
        {
            normalized = normalized[4..];
        }

        var candidates = await query
            .OrderByDescending(b => b.CreatedAt)
            .Take(250)
            .ToListAsync(cancellationToken);

        return candidates.FirstOrDefault(b =>
            b.Id.ToString("N").StartsWith(normalized, StringComparison.OrdinalIgnoreCase) ||
            ConfirmationCode(b.Id).Equals(key, StringComparison.OrdinalIgnoreCase));
    }

    public static async Task<Room?> ResolveRoomAsync(
        ApplicationDbContext db,
        string? roomNumberOrId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(roomNumberOrId)) return null;
        var key = roomNumberOrId.Trim();

        if (Guid.TryParse(key, out var roomId))
        {
            return await db.Rooms.FirstOrDefaultAsync(r => r.Id == roomId, cancellationToken);
        }

        var digits = new string(key.Where(char.IsDigit).ToArray());
        if (int.TryParse(digits, out var roomNum))
        {
            return await db.Rooms.FirstOrDefaultAsync(r => r.RoomNumber == roomNum, cancellationToken);
        }

        return await db.Rooms.FirstOrDefaultAsync(
            r => r.Name.ToLower().Contains(key.ToLower()),
            cancellationToken);
    }

    public static decimal ComputeBalanceDue(Booking booking, decimal unsettledRoomServiceCharges)
    {
        var extraCharges = booking.FolioCharges?.Sum(c => c.Amount) ?? 0m;
        var totalCharges = Math.Max(0m, (decimal)booking.TotalPrice - booking.DiscountAmount + booking.TaxAmount + extraCharges + unsettledRoomServiceCharges);

        var folioPaid = booking.FolioPayments?.Where(p => !string.Equals(p.TransactionType, "Refund", StringComparison.OrdinalIgnoreCase)).Sum(p => p.Amount) ?? 0m;
        var folioRefund = booking.FolioPayments?.Where(p => string.Equals(p.TransactionType, "Refund", StringComparison.OrdinalIgnoreCase)).Sum(p => p.Amount) ?? 0m;
        var netPaid = folioPaid - folioRefund;

        var isLegacyWebsiteConfirmed = string.Equals(booking.BookingSource, "Website", StringComparison.OrdinalIgnoreCase) &&
                                       booking.Status is BookingStatus.Confirmed or BookingStatus.CheckedIn or BookingStatus.Completed;
        if ((booking.PaidAt.HasValue || isLegacyWebsiteConfirmed) && (booking.FolioPayments is null || booking.FolioPayments.Count == 0))
        {
            netPaid = Math.Max(0m, (decimal)booking.TotalPrice - booking.DiscountAmount + booking.TaxAmount);
        }

        return Math.Max(0m, totalCharges - netPaid);
    }

    public static DateOnly TodayBd() => DateOnly.FromDateTime(BdTimeHelper.NowBd());

    public static CancellationPolicyResult ComputeCancellation(Booking booking) =>
        BookingPolicyHelper.CalculateCancellationPolicy(booking);
}
