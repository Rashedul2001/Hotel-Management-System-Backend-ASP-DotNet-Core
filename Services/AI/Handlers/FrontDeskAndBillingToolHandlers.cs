using System.Text.Json;
using Hotel_Management_System_Backend_dotNet.Common.Constants;
using Hotel_Management_System_Backend_dotNet.Common.Time;
using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.DTOs.AI;
using Hotel_Management_System_Backend_dotNet.DTOs.Loyalty;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Entities.Authorization;
using Hotel_Management_System_Backend_dotNet.Hubs;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Services.AI.Handlers;

public sealed class FrontDeskAndBillingToolHandlers(
    ApplicationDbContext db,
    UserManager<ApplicationUser> userManager,
    ILoyaltyService loyaltyService,
    IAuditService auditService,
    INotificationDispatcher notificationDispatcher,
    IHubContext<DashboardHub> hubContext)
{
    private readonly ApplicationDbContext _db = db;
    private readonly UserManager<ApplicationUser> _userManager = userManager;
    private readonly ILoyaltyService _loyalty = loyaltyService;
    private readonly IAuditService _audit = auditService;
    private readonly INotificationDispatcher _notifications = notificationDispatcher;
    private readonly IHubContext<DashboardHub> _hub = hubContext;

    private static bool CanOperateFrontDesk(ChatCallerIdentity caller)
    {
        var p = caller.PmsContext;
        if (p is null) return false;
        return p.IsAdmin || p.IsFrontDeskManager ||
               (p.IsStaff && string.Equals(p.DepartmentScope, DepartmentScopes.FrontDesk, StringComparison.OrdinalIgnoreCase));
    }

    private static bool CanManageBilling(ChatCallerIdentity caller)
    {
        var p = caller.PmsContext;
        return p is not null && (p.IsAdmin || p.IsFrontDeskManager || p.IsFinanceManager);
    }

    private static bool CanManageFrontDeskAdminActions(ChatCallerIdentity caller)
    {
        var p = caller.PmsContext;
        return p is not null && (p.IsAdmin || p.IsFrontDeskManager);
    }

    public async Task<ToolRunResult> HandleReadAsync(
        string toolName,
        JsonElement args,
        ChatCallerIdentity caller,
        CancellationToken ct)
    {
        return toolName switch
        {
            ChatToolNames.GetFrontDeskOperations => await GetFrontDeskOpsAsync(args, caller, ct),
            ChatToolNames.GetGuestBillingAndFolios => await GetBillingFoliosAsync(args, caller, ct),
            ChatToolNames.LookupGuestLoyalty => await LookupGuestLoyaltyAsync(args, caller, ct),
            ChatToolNames.GetContactInquiries => await GetContactInquiriesAsync(args, caller, ct),
            _ => ToolRunResult.Fail($"Unsupported Front Desk read tool '{toolName}'.")
        };
    }

    public async Task<ToolRunResult> StageMutationAsync(
        string toolName,
        JsonElement args,
        ChatCallerIdentity caller,
        CancellationToken ct)
    {
        return toolName switch
        {
            ChatToolNames.CheckInReservation => await StageCheckInAsync(args, caller, ct),
            ChatToolNames.CheckOutReservation => await StageCheckOutAsync(args, caller, ct),
            ChatToolNames.ReassignBookingRoom => await StageReassignRoomAsync(args, caller, ct),
            ChatToolNames.CreateWalkInReservation => await StageWalkInAsync(args, caller, ct),
            ChatToolNames.SettleBookingPayment => await StageSettlePaymentAsync(args, caller, ct),
            ChatToolNames.AddFolioCharge => await StageAddFolioChargeAsync(args, caller, ct),
            ChatToolNames.CancelReservationStaff => await StageCancelStaffAsync(args, caller, ct),
            ChatToolNames.AdjustGuestLoyalty => await StageAdjustLoyaltyAsync(args, caller, ct),
            _ => ToolRunResult.Fail($"Unsupported Front Desk mutating tool '{toolName}'.")
        };
    }

    public async Task<ToolRunResult> ExecuteMutationAsync(
        string toolName,
        JsonElement args,
        ChatCallerIdentity caller,
        CancellationToken ct)
    {
        return toolName switch
        {
            ChatToolNames.CheckInReservation => await ExecuteCheckInAsync(args, caller, ct),
            ChatToolNames.CheckOutReservation => await ExecuteCheckOutAsync(args, caller, ct),
            ChatToolNames.ReassignBookingRoom => await ExecuteReassignRoomAsync(args, caller, ct),
            ChatToolNames.CreateWalkInReservation => await ExecuteWalkInAsync(args, caller, ct),
            ChatToolNames.SettleBookingPayment => await ExecuteSettlePaymentAsync(args, caller, ct),
            ChatToolNames.AddFolioCharge => await ExecuteAddFolioChargeAsync(args, caller, ct),
            ChatToolNames.CancelReservationStaff => await ExecuteCancelStaffAsync(args, caller, ct),
            ChatToolNames.AdjustGuestLoyalty => await ExecuteAdjustLoyaltyAsync(args, caller, ct),
            _ => ToolRunResult.Fail($"Unsupported Front Desk mutating tool '{toolName}'.")
        };
    }

    // -------------------------------------------------------------------------
    // READS
    // -------------------------------------------------------------------------

    private async Task<ToolRunResult> GetFrontDeskOpsAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!CanOperateFrontDesk(caller)) return ToolRunResult.Fail("Access denied for Front Desk operations.");

        var queryText = ChatToolArgs.GetString(args, "query")?.ToLowerInvariant();
        var statusText = ChatToolArgs.GetString(args, "status");
        var today = ChatToolArgs.TodayBd();

        var bookings = await _db.Bookings
            .AsNoTracking()
            .Include(b => b.Room)
            .Include(b => b.FolioCharges)
            .Include(b => b.FolioPayments)
            .OrderByDescending(b => b.CreatedAt)
            .Take(200)
            .ToListAsync(ct);

        var bookingIds = bookings.Select(b => b.Id).ToList();
        var rsByBooking = await _db.RoomServiceOrders
            .AsNoTracking()
            .Where(o => o.BookingId.HasValue && bookingIds.Contains(o.BookingId.Value) &&
                        o.PaymentStatus == "RoomCharge" && o.Status != "Cancelled")
            .GroupBy(o => o.BookingId!.Value)
            .ToDictionaryAsync(g => g.Key, g => g.Sum(x => x.TotalAmount), ct);

        IEnumerable<Booking> filtered = bookings;
        if (!string.IsNullOrWhiteSpace(statusText))
        {
            filtered = filtered.Where(b => b.Status.ToString().Equals(statusText.Replace("-", ""), StringComparison.OrdinalIgnoreCase));
        }
        if (!string.IsNullOrWhiteSpace(queryText))
        {
            filtered = filtered.Where(b =>
                b.GuestName.ToLower().Contains(queryText) ||
                b.GuestEmail.ToLower().Contains(queryText) ||
                ChatToolArgs.ConfirmationCode(b.Id).ToLower().Contains(queryText) ||
                (b.Room != null && b.Room.RoomNumber.ToString().Contains(queryText)));
        }

        var arrivalsToday = bookings.Where(b => b.CheckInDate == today && b.Status == BookingStatus.Confirmed).ToList();
        var departuresToday = bookings.Where(b => b.CheckOutDate == today && b.Status == BookingStatus.CheckedIn).ToList();
        var inHouse = bookings.Where(b => b.Status == BookingStatus.CheckedIn).ToList();

        object MapBrief(Booking b) => new
        {
            b.Id,
            ConfirmationNumber = ChatToolArgs.ConfirmationCode(b.Id),
            b.GuestName,
            b.GuestPhone,
            RoomNumber = b.Room?.RoomNumber ?? 0,
            RoomName = b.Room?.Name ?? "Room",
            b.CheckInDate,
            b.CheckOutDate,
            Status = b.Status.ToString(),
            BalanceDueBdt = ChatToolArgs.ComputeBalanceDue(b, rsByBooking.GetValueOrDefault(b.Id, 0m))
        };

        return ToolRunResult.Success(new
        {
            todayBd = today.ToString("yyyy-MM-dd"),
            counts = new
            {
                arrivalsToday = arrivalsToday.Count,
                departuresToday = departuresToday.Count,
                inHouseCount = inHouse.Count
            },
            arrivalsToday = arrivalsToday.Take(10).Select(MapBrief),
            departuresToday = departuresToday.Take(10).Select(MapBrief),
            matchingReservations = filtered.Take(15).Select(MapBrief)
        }, [
            new ChatLinkSuggestion { Label = "Front Desk Command", Href = "/pms/front-desk" },
            new ChatLinkSuggestion { Label = "Arrivals Queue", Href = "/pms/front-desk/arrivals" },
            new ChatLinkSuggestion { Label = "Departures Queue", Href = "/pms/front-desk/departures" }
        ]);
    }

    private async Task<ToolRunResult> GetBillingFoliosAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!CanManageBilling(caller)) return ToolRunResult.Fail("Access denied for Guest Billing & Folios.");

        var queryText = ChatToolArgs.GetString(args, "query")?.ToLowerInvariant();
        var outstandingOnly = ChatToolArgs.GetBool(args, "outstandingOnly") ?? false;

        var bookings = await _db.Bookings
            .AsNoTracking()
            .Include(b => b.Room)
            .Include(b => b.FolioCharges)
            .Include(b => b.FolioPayments)
            .Where(b => b.Status != BookingStatus.Cancelled && b.Status != BookingStatus.NoShow)
            .OrderByDescending(b => b.CreatedAt)
            .Take(120)
            .ToListAsync(ct);

        var ids = bookings.Select(b => b.Id).ToList();
        var rsByBooking = await _db.RoomServiceOrders
            .AsNoTracking()
            .Where(o => o.BookingId.HasValue && ids.Contains(o.BookingId.Value) &&
                        o.PaymentStatus == "RoomCharge" && o.Status != "Cancelled")
            .GroupBy(o => o.BookingId!.Value)
            .ToDictionaryAsync(g => g.Key, g => g.Sum(x => x.TotalAmount), ct);

        var folios = bookings.Select(b =>
        {
            var rs = rsByBooking.GetValueOrDefault(b.Id, 0m);
            var bal = ChatToolArgs.ComputeBalanceDue(b, rs);
            return new
            {
                b.Id,
                ConfirmationNumber = ChatToolArgs.ConfirmationCode(b.Id),
                b.GuestName,
                RoomNumber = b.Room?.RoomNumber ?? 0,
                Status = b.Status.ToString(),
                RoomPriceBdt = b.TotalPrice,
                IncidentalChargesBdt = b.FolioCharges.Sum(c => c.Amount),
                RoomServiceChargesBdt = rs,
                BalanceDueBdt = bal
            };
        }).AsEnumerable();

        if (!string.IsNullOrWhiteSpace(queryText))
        {
            folios = folios.Where(f =>
                f.GuestName.ToLower().Contains(queryText) ||
                f.ConfirmationNumber.ToLower().Contains(queryText) ||
                f.RoomNumber.ToString().Contains(queryText));
        }

        if (outstandingOnly)
        {
            folios = folios.Where(f => f.BalanceDueBdt > 0m);
        }

        var list = folios.Take(20).ToList();
        return ToolRunResult.Success(new
        {
            count = list.Count,
            totalOutstandingBdt = list.Sum(f => f.BalanceDueBdt),
            folios = list
        }, [
            new ChatLinkSuggestion { Label = "Guest Folios", Href = "/pms/billing" },
            new ChatLinkSuggestion { Label = "Cashier Desk", Href = "/pms/front-desk/cashier" }
        ]);
    }

    private async Task<ToolRunResult> LookupGuestLoyaltyAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!CanManageFrontDeskAdminActions(caller)) return ToolRunResult.Fail("Access denied for Guest Directory & Loyalty.");

        var query = (ChatToolArgs.GetString(args, "query") ?? string.Empty).ToLowerInvariant();
        var guests = await _db.Users
            .AsNoTracking()
            .Include(u => u.Profile)
            .Where(u => u.FullName.ToLower().Contains(query) ||
                        (u.Email != null && u.Email.ToLower().Contains(query)) ||
                        (u.Profile != null && u.Profile.MembershipNumber != null && u.Profile.MembershipNumber.ToLower().Contains(query)))
            .Take(12)
            .ToListAsync(ct);

        var settings = await _loyalty.GetProgramSettingsAsync(ct);
        var results = new List<object>();

        foreach (var g in guests)
        {
            var roles = await _userManager.GetRolesAsync(g);
            if (!roles.Contains(Roles.Guest)) continue;

            var stayCount = await _db.Bookings.AsNoTracking().CountAsync(b => b.UserId == g.Id && b.Status != BookingStatus.Cancelled, ct);
            results.Add(new
            {
                g.Id,
                g.FullName,
                g.Email,
                g.PhoneNumber,
                StayCount = stayCount,
                LoyaltyTier = _loyalty.NormalizeTier(g.Profile?.LoyaltyTier),
                Points = g.Profile?.LoyaltyPoints ?? 0,
                MembershipNumber = g.Profile?.MembershipNumber,
                IsVip = _loyalty.IsVipStatus(g.Profile?.LoyaltyTier, g.Profile?.IsVipOverride ?? false),
                g.Profile?.VipNotes
            });
        }

        return ToolRunResult.Success(new
        {
            frontDeskGoodwillCap = caller.PmsContext!.IsAdmin ? (int?)null : settings.FrontDeskGoodwillCap,
            guests = results
        }, [new ChatLinkSuggestion { Label = "Guests & VIP Loyalty", Href = "/pms/guests/vip" }]);
    }

    private async Task<ToolRunResult> GetContactInquiriesAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!CanManageFrontDeskAdminActions(caller)) return ToolRunResult.Fail("Access denied for Guest Inquiries.");

        var statusFilter = ChatToolArgs.GetString(args, "status");
        var isAdmin = caller.PmsContext!.IsAdmin;

        var query = _db.ContactMessages.AsNoTracking().AsQueryable();

        // FrontDeskManager is strictly scoped out of "events" inquiries
        if (!isAdmin)
        {
            query = query.Where(c => c.InquiryType != "events");
        }

        if (!string.IsNullOrWhiteSpace(statusFilter) && Enum.TryParse<ContactStatus>(statusFilter, true, out var parsedStatus))
        {
            query = query.Where(c => c.Status == parsedStatus);
        }

        var items = await query
            .OrderByDescending(c => c.CreatedAt)
            .Take(20)
            .Select(c => new
            {
                c.Id,
                c.FullName,
                c.Email,
                c.InquiryType,
                c.Subject,
                Status = c.Status.ToString(),
                c.CreatedAt,
                Preview = c.Message.Length > 120 ? c.Message.Substring(0, 120) + "..." : c.Message
            })
            .ToListAsync(ct);

        return ToolRunResult.Success(new { count = items.Count, inquiries = items },
            [new ChatLinkSuggestion { Label = "Guest Inquiries", Href = "/pms/contact-messages" }]);
    }

    // -------------------------------------------------------------------------
    // STAGING & EXECUTION
    // -------------------------------------------------------------------------

    private async Task<ToolRunResult> StageCheckInAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!CanOperateFrontDesk(caller)) return ToolRunResult.Fail("Access denied for Front Desk Check-In.");

        var booking = await ChatToolArgs.ResolveBookingAsync(_db, ChatToolArgs.GetString(args, "bookingIdOrConfirmation"), true, ct);
        if (booking is null) return ToolRunResult.Fail("Reservation not found.");
        if (booking.Status is BookingStatus.Cancelled or BookingStatus.Completed or BookingStatus.NoShow)
            return ToolRunResult.Fail($"Cannot check in reservation while status is '{booking.Status}'.");
        if (booking.Status == BookingStatus.CheckedIn)
            return ToolRunResult.Fail("Guest is already checked in.");

        var conf = ChatToolArgs.ConfirmationCode(booking.Id);
        return ToolRunResult.Stage(new StagedActionDraft
        {
            ActionTitle = $"Check In {booking.GuestName} ({conf})",
            ImpactSummary = $"Marks reservation {conf} as CheckedIn, sets Room #{booking.Room?.RoomNumber ?? 0} to Occupied, and unlocks In-Room Dining for the guest.",
            IsDestructive = false,
            Details =
            [
                new() { Label = "Guest", Value = booking.GuestName },
                new() { Label = "Room", Value = $"#{booking.Room?.RoomNumber ?? 0} · {booking.Room?.Name ?? "Room"}" },
                new() { Label = "Stay", Value = $"{booking.CheckInDate:dd MMM} → {booking.CheckOutDate:dd MMM}" },
                new() { Label = "Current Status", Value = booking.Status.ToString() }
            ]
        });
    }

    private async Task<ToolRunResult> ExecuteCheckInAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!CanOperateFrontDesk(caller)) return ToolRunResult.Fail("Forbidden.");

        var booking = await ChatToolArgs.ResolveBookingAsync(_db, ChatToolArgs.GetString(args, "bookingIdOrConfirmation"), true, ct);
        if (booking is null) return ToolRunResult.Fail("Reservation not found.");
        if (booking.Status is BookingStatus.Cancelled or BookingStatus.Completed or BookingStatus.NoShow)
            return ToolRunResult.Fail($"Cannot check in reservation with status '{booking.Status}'.");

        booking.Status = BookingStatus.CheckedIn;
        booking.UpdatedAt = DateTime.UtcNow;
        if (booking.Room != null) booking.Room.Status = Statuses.Occupied;

        await _db.SaveChangesAsync(ct);

        var conf = ChatToolArgs.ConfirmationCode(booking.Id);
        await _notifications.DispatchToStaffAsync(
            new NotificationDispatchRequest(
                Title: $"Check-In Complete: {booking.GuestName}",
                Message: $"Guest checked in to Room #{booking.Room?.RoomNumber ?? 0} by {caller.DisplayName}.",
                Type: "booking",
                Link: "/pms/front-desk"
            ),
            targetRole: Roles.FrontDeskManager,
            saveToDatabase: true,
            cancellationToken: ct);

        if (!string.IsNullOrWhiteSpace(booking.UserId))
        {
            await _notifications.DispatchToUserAsync(
                booking.UserId,
                new NotificationDispatchRequest(
                    Title: "Welcome! Check-In Complete",
                    Message: $"You are checked in to Room #{booking.Room?.RoomNumber ?? 0}. Enjoy your stay!",
                    Type: "booking",
                    Link: $"/bookings/{booking.Id}"
                ),
                NotificationCategory.BookingUpdates,
                saveToDatabase: true,
                cancellationToken: ct);
        }

        await _audit.LogAsync("ChatbotCheckIn", "FrontDesk", "Booking", booking.Id.ToString(),
            $"Checked in {booking.GuestName} ({conf}) to Room #{booking.Room?.RoomNumber ?? 0} via AI Assistant");

        await _hub.Clients.Group(DashboardHub.GroupName).SendAsync("DashboardUpdated",
            new { type = "checkin", bookingId = booking.Id }, ct);

        return ToolRunResult.Success(new
        {
            confirmationNumber = conf,
            guestName = booking.GuestName,
            roomNumber = booking.Room?.RoomNumber,
            status = "CheckedIn",
            message = $"{booking.GuestName} checked in to Room #{booking.Room?.RoomNumber ?? 0}."
        }, [new ChatLinkSuggestion { Label = "Front Desk Queue", Href = "/pms/front-desk/in-house" }]);
    }

    private async Task<ToolRunResult> StageCheckOutAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!CanOperateFrontDesk(caller)) return ToolRunResult.Fail("Access denied for Front Desk Check-Out.");

        var booking = await ChatToolArgs.ResolveBookingAsync(_db, ChatToolArgs.GetString(args, "bookingIdOrConfirmation"), true, ct);
        if (booking is null) return ToolRunResult.Fail("Reservation not found.");
        if (booking.Status is BookingStatus.Cancelled or BookingStatus.Completed or BookingStatus.NoShow)
            return ToolRunResult.Fail($"Cannot check out reservation while status is '{booking.Status}'.");

        var rsTotal = await _db.RoomServiceOrders.AsNoTracking()
            .Where(o => o.BookingId == booking.Id && o.PaymentStatus == "RoomCharge" && o.Status != "Cancelled")
            .SumAsync(o => (decimal?)o.TotalAmount, ct) ?? 0m;
        var balanceDue = ChatToolArgs.ComputeBalanceDue(booking, rsTotal);
        var conf = ChatToolArgs.ConfirmationCode(booking.Id);

        var warn = balanceDue > 0m
            ? $" Note: Unpaid folio balance of ৳{balanceDue:N0} BDT remains."
            : " Folio balance is settled.";

        return ToolRunResult.Stage(new StagedActionDraft
        {
            ActionTitle = $"Check Out {booking.GuestName} ({conf})",
            ImpactSummary = $"Marks {conf} Completed, sets Room #{booking.Room?.RoomNumber ?? 0} to Cleaning, creates a High-priority housekeeping task, and awards loyalty points.{warn}",
            IsDestructive = balanceDue > 0m,
            Details =
            [
                new() { Label = "Guest", Value = booking.GuestName },
                new() { Label = "Room", Value = $"#{booking.Room?.RoomNumber ?? 0}" },
                new() { Label = "Balance Due", Value = $"৳{balanceDue:N0} BDT" },
                new() { Label = "Next Room Status", Value = "Cleaning (+ Auto Housekeeping Task)" }
            ]
        });
    }

    private async Task<ToolRunResult> ExecuteCheckOutAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!CanOperateFrontDesk(caller)) return ToolRunResult.Fail("Forbidden.");

        var booking = await ChatToolArgs.ResolveBookingAsync(_db, ChatToolArgs.GetString(args, "bookingIdOrConfirmation"), true, ct);
        if (booking is null) return ToolRunResult.Fail("Reservation not found.");
        if (booking.Status is BookingStatus.Cancelled or BookingStatus.Completed or BookingStatus.NoShow)
            return ToolRunResult.Fail($"Cannot check out reservation with status '{booking.Status}'.");

        booking.Status = BookingStatus.Completed;
        booking.CheckedOutAt = DateTime.UtcNow;
        booking.UpdatedAt = DateTime.UtcNow;

        if (booking.Room != null)
        {
            booking.Room.Status = Statuses.Cleaning;
            var hasTask = await _db.HousekeepingTasks.AnyAsync(t => t.RoomId == booking.Room.Id && t.Status != "Clean", ct);
            if (!hasTask)
            {
                _db.HousekeepingTasks.Add(new HousekeepingTask
                {
                    RoomId = booking.Room.Id,
                    RoomNumber = booking.Room.RoomNumber,
                    RoomCategory = booking.Room.Category ?? "Standard",
                    Priority = "High",
                    Status = "Pending",
                    AssignedAttendant = "Housekeeping Staff",
                    DueTime = BdTimeHelper.FormatFutureBdTime(TimeSpan.FromHours(2)),
                    CreatedAt = DateTime.UtcNow
                });
            }
        }

        await _db.SaveChangesAsync(ct);
        await _loyalty.AwardStayPointsAsync(booking, caller.UserId, ct);

        var conf = ChatToolArgs.ConfirmationCode(booking.Id);
        await _notifications.DispatchToStaffAsync(
            new NotificationDispatchRequest(
                Title: $"Check-Out Complete: {booking.GuestName}",
                Message: $"Room #{booking.Room?.RoomNumber ?? 0} checked out and scheduled for Cleaning.",
                Type: "housekeeping",
                Link: "/pms/housekeeping"
            ),
            targetRole: Roles.HotelServiceManager,
            saveToDatabase: true,
            cancellationToken: ct);

        await _audit.LogAsync("ChatbotCheckOut", "FrontDesk", "Booking", booking.Id.ToString(),
            $"Checked out {booking.GuestName} ({conf}) from Room #{booking.Room?.RoomNumber ?? 0} via AI Assistant");

        await _hub.Clients.Group(DashboardHub.GroupName).SendAsync("DashboardUpdated",
            new { type = "checkout", bookingId = booking.Id }, ct);

        return ToolRunResult.Success(new
        {
            confirmationNumber = conf,
            guestName = booking.GuestName,
            roomNumber = booking.Room?.RoomNumber,
            status = "Completed",
            roomStatus = "Cleaning",
            message = $"Checked out {booking.GuestName}; Room #{booking.Room?.RoomNumber ?? 0} moved to Cleaning."
        }, [new ChatLinkSuggestion { Label = "Departures Desk", Href = "/pms/front-desk/departures" }]);
    }

    private async Task<ToolRunResult> StageReassignRoomAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!CanOperateFrontDesk(caller)) return ToolRunResult.Fail("Access denied.");

        var booking = await ChatToolArgs.ResolveBookingAsync(_db, ChatToolArgs.GetString(args, "bookingIdOrConfirmation"), true, ct);
        if (booking is null) return ToolRunResult.Fail("Reservation not found.");
        if (booking.Status is BookingStatus.Cancelled or BookingStatus.Completed or BookingStatus.NoShow)
            return ToolRunResult.Fail($"Cannot reassign room when status is '{booking.Status}'.");

        var newRoomNum = ChatToolArgs.GetInt(args, "newRoomNumber");
        if (!newRoomNum.HasValue) return ToolRunResult.Fail("newRoomNumber is required.");

        var newRoom = await _db.Rooms.AsNoTracking().FirstOrDefaultAsync(r => r.RoomNumber == newRoomNum.Value, ct);
        if (newRoom is null) return ToolRunResult.Fail($"Room #{newRoomNum.Value} not found.");
        if (newRoom.Status is Statuses.Maintenance or Statuses.Blocked)
            return ToolRunResult.Fail($"Room #{newRoom.RoomNumber} is in {newRoom.Status} status.");

        var conflict = await _db.Bookings.AnyAsync(b =>
            b.Id != booking.Id &&
            b.RoomId == newRoom.Id &&
            booking.CheckInDate < b.CheckOutDate &&
            booking.CheckOutDate > b.CheckInDate &&
            (b.Status == BookingStatus.Confirmed || b.Status == BookingStatus.CheckedIn), ct);
        if (conflict) return ToolRunResult.Fail($"Room #{newRoom.RoomNumber} is already occupied or booked for those dates.");

        var conf = ChatToolArgs.ConfirmationCode(booking.Id);
        return ToolRunResult.Stage(new StagedActionDraft
        {
            ActionTitle = $"Transfer {booking.GuestName} ({conf}) → Room #{newRoom.RoomNumber}",
            ImpactSummary = $"Reassigns {conf} from Room #{booking.Room?.RoomNumber ?? 0} to Room #{newRoom.RoomNumber}" +
                            (booking.Status == BookingStatus.CheckedIn ? " (old room moves to Cleaning, new room becomes Occupied)." : "."),
            IsDestructive = false,
            Details =
            [
                new() { Label = "Booking", Value = conf },
                new() { Label = "From Room", Value = $"#{booking.Room?.RoomNumber ?? 0}" },
                new() { Label = "To Room", Value = $"#{newRoom.RoomNumber} ({newRoom.Category})" }
            ]
        });
    }

    private async Task<ToolRunResult> ExecuteReassignRoomAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!CanOperateFrontDesk(caller)) return ToolRunResult.Fail("Forbidden.");

        var booking = await ChatToolArgs.ResolveBookingAsync(_db, ChatToolArgs.GetString(args, "bookingIdOrConfirmation"), true, ct);
        if (booking is null) return ToolRunResult.Fail("Reservation not found.");

        var newRoomNum = ChatToolArgs.GetInt(args, "newRoomNumber");
        var newRoom = newRoomNum.HasValue ? await _db.Rooms.FirstOrDefaultAsync(r => r.RoomNumber == newRoomNum.Value, ct) : null;
        if (newRoom is null) return ToolRunResult.Fail("Target room not found.");

        var oldRoom = booking.Room;
        if (booking.Status == BookingStatus.CheckedIn)
        {
            if (oldRoom != null)
            {
                oldRoom.Status = Statuses.Cleaning;
                oldRoom.UpdatedAt = DateTime.UtcNow;
            }
            newRoom.Status = Statuses.Occupied;
            newRoom.UpdatedAt = DateTime.UtcNow;
        }

        booking.RoomId = newRoom.Id;
        booking.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync("ChatbotRoomTransfer", "FrontDesk", "Booking", booking.Id.ToString(),
            $"Transferred {booking.GuestName} from Room #{oldRoom?.RoomNumber ?? 0} to Room #{newRoom.RoomNumber}");

        return ToolRunResult.Success(new
        {
            confirmationNumber = ChatToolArgs.ConfirmationCode(booking.Id),
            fromRoom = oldRoom?.RoomNumber,
            toRoom = newRoom.RoomNumber,
            message = $"Transferred {booking.GuestName} to Room #{newRoom.RoomNumber}."
        }, [new ChatLinkSuggestion { Label = "Room Transfers", Href = "/pms/front-desk/room-transfers" }]);
    }

    private async Task<ToolRunResult> StageWalkInAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!CanOperateFrontDesk(caller)) return ToolRunResult.Fail("Access denied.");

        var roomNum = ChatToolArgs.GetInt(args, "roomNumber");
        if (!roomNum.HasValue) return ToolRunResult.Fail("roomNumber is required.");
        if (!ChatToolArgs.TryParseDateOnly(ChatToolArgs.GetString(args, "checkInDate"), out var checkIn) ||
            !ChatToolArgs.TryParseDateOnly(ChatToolArgs.GetString(args, "checkOutDate"), out var checkOut) ||
            checkOut <= checkIn)
        {
            return ToolRunResult.Fail("Valid checkInDate and checkOutDate (YYYY-MM-DD) are required.");
        }

        var guestName = ChatToolArgs.GetString(args, "guestName");
        var guestEmail = ChatToolArgs.GetString(args, "guestEmail");
        var guestPhone = ChatToolArgs.GetString(args, "guestPhone");
        if (string.IsNullOrWhiteSpace(guestName) || string.IsNullOrWhiteSpace(guestEmail) || string.IsNullOrWhiteSpace(guestPhone))
            return ToolRunResult.Fail("guestName, guestEmail, and guestPhone are required.");

        var room = await _db.Rooms.AsNoTracking().FirstOrDefaultAsync(r => r.RoomNumber == roomNum.Value, ct);
        if (room is null) return ToolRunResult.Fail($"Room #{roomNum.Value} not found.");
        if (room.Status is Statuses.Maintenance or Statuses.Blocked)
            return ToolRunResult.Fail($"Room #{room.RoomNumber} is in {room.Status} status.");

        var now = DateTime.UtcNow;
        var conflict = await _db.Bookings.AnyAsync(b =>
            b.RoomId == room.Id &&
            checkIn < b.CheckOutDate &&
            checkOut > b.CheckInDate &&
            (b.Status == BookingStatus.Confirmed || b.Status == BookingStatus.CheckedIn ||
             (b.Status == BookingStatus.PendingPayment && b.PaymentExpiresAt > now)), ct);
        if (conflict) return ToolRunResult.Fail($"Room #{room.RoomNumber} is already reserved for those dates.");

        var nights = Math.Max(1, checkOut.DayNumber - checkIn.DayNumber);
        var total = room.Price * nights;

        return ToolRunResult.Stage(new StagedActionDraft
        {
            ActionTitle = $"Create Walk-In Reservation (Room #{room.RoomNumber})",
            ImpactSummary = $"Creates a Confirmed reservation for {guestName} in Room #{room.RoomNumber} ({nights} night(s), ৳{total:N0} BDT).",
            IsDestructive = false,
            Details =
            [
                new() { Label = "Guest", Value = $"{guestName} ({guestEmail})" },
                new() { Label = "Room", Value = $"#{room.RoomNumber} · {room.Name}" },
                new() { Label = "Dates", Value = $"{checkIn:dd MMM} → {checkOut:dd MMM} ({nights} nights)" },
                new() { Label = "Total Rate", Value = $"৳{total:N0} BDT" }
            ]
        });
    }

    private async Task<ToolRunResult> ExecuteWalkInAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!CanOperateFrontDesk(caller)) return ToolRunResult.Fail("Forbidden.");

        var roomNum = ChatToolArgs.GetInt(args, "roomNumber") ?? 0;
        var room = await _db.Rooms.FirstOrDefaultAsync(r => r.RoomNumber == roomNum, ct);
        if (room is null) return ToolRunResult.Fail("Room not found.");

        ChatToolArgs.TryParseDateOnly(ChatToolArgs.GetString(args, "checkInDate"), out var checkIn);
        ChatToolArgs.TryParseDateOnly(ChatToolArgs.GetString(args, "checkOutDate"), out var checkOut);
        var nights = Math.Max(1, checkOut.DayNumber - checkIn.DayNumber);
        var total = room.Price * nights;

        var guestEmail = ChatToolArgs.GetString(args, "guestEmail") ?? string.Empty;
        var existingGuest = await _userManager.FindByEmailAsync(guestEmail);
        var paymentMethod = ChatToolArgs.GetString(args, "paymentMethod") ?? "PayAtHotel";
        var isPaidNow = paymentMethod is "Cash" or "Card";

        var booking = new Booking
        {
            RoomId = room.Id,
            UserId = existingGuest?.Id,
            CheckInDate = checkIn,
            CheckOutDate = checkOut,
            GuestsCount = Math.Max(1, ChatToolArgs.GetInt(args, "guestsCount") ?? 1),
            TotalPrice = total,
            Status = BookingStatus.Confirmed,
            GuestName = ChatToolArgs.GetString(args, "guestName") ?? "Walk-In Guest",
            GuestEmail = guestEmail,
            GuestPhone = ChatToolArgs.GetString(args, "guestPhone") ?? string.Empty,
            GuestNidNumber = ChatToolArgs.GetString(args, "guestNidNumber"),
            SpecialRequests = ChatToolArgs.GetString(args, "specialRequests"),
            BookingSource = ChatToolArgs.GetString(args, "bookingSource") ?? "WalkIn",
            CreatedByStaffId = caller.UserId,
            PaymentMethod = paymentMethod,
            PaidAt = isPaidNow ? DateTime.UtcNow : null,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

        _db.Bookings.Add(booking);
        if (isPaidNow)
        {
            var refCode = "WALKIN-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
            _db.FolioPayments.Add(new FolioPayment
            {
                BookingId = booking.Id,
                TransactionType = "Payment",
                PaymentMethod = paymentMethod,
                Amount = total,
                ReferenceNumber = refCode,
                Notes = "Walk-in upfront settlement via AI Assistant",
                ProcessedByUserId = caller.UserId,
                PaidAt = DateTime.UtcNow
            });
            _db.FinanceTransactions.Add(new FinanceTransaction
            {
                Type = "Income",
                Category = "RoomBooking",
                Title = $"Walk-In Booking: Room #{room.RoomNumber} ({booking.GuestName})",
                Amount = total,
                PaymentMethod = paymentMethod,
                ReferenceType = "Booking",
                ReferenceId = booking.Id.ToString(),
                RecordedByUserId = caller.UserId,
                TransactionDate = DateTime.UtcNow
            });
        }

        await _db.SaveChangesAsync(ct);
        var conf = ChatToolArgs.ConfirmationCode(booking.Id);
        await _audit.LogAsync("ChatbotStaffCreateBooking", "Reservations", "Booking", booking.Id.ToString(),
            $"Staff created {booking.BookingSource} reservation {conf} for {booking.GuestName} in Room #{room.RoomNumber}");

        return ToolRunResult.Success(new
        {
            bookingId = booking.Id,
            confirmationNumber = conf,
            roomNumber = room.RoomNumber,
            totalBdt = total,
            status = "Confirmed",
            message = $"Walk-in reservation {conf} created for {booking.GuestName} in Room #{room.RoomNumber}."
        }, [new ChatLinkSuggestion { Label = "Open Reservations", Href = "/pms/reservations" }]);
    }

    private async Task<ToolRunResult> StageSettlePaymentAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!CanManageBilling(caller)) return ToolRunResult.Fail("Only FrontDeskManager, FinanceManager, or Admins can settle payments.");

        var booking = await ChatToolArgs.ResolveBookingAsync(_db, ChatToolArgs.GetString(args, "bookingIdOrConfirmation"), true, ct);
        if (booking is null) return ToolRunResult.Fail("Reservation not found.");
        if (booking.Status is BookingStatus.Cancelled or BookingStatus.NoShow)
            return ToolRunResult.Fail($"Cannot settle cancelled/no-show reservation ({booking.Status}).");

        var rsTotal = await _db.RoomServiceOrders.AsNoTracking()
            .Where(o => o.BookingId == booking.Id && o.PaymentStatus == "RoomCharge" && o.Status != "Cancelled")
            .SumAsync(o => (decimal?)o.TotalAmount, ct) ?? 0m;
        var balanceDue = ChatToolArgs.ComputeBalanceDue(booking, rsTotal);
        var amount = ChatToolArgs.GetDecimal(args, "amount") ?? balanceDue;
        if (amount <= 0m) return ToolRunResult.Fail("Balance is already ৳0 or payment amount must be positive.");

        var method = ChatToolArgs.GetString(args, "paymentMethod") ?? "Cash";
        var conf = ChatToolArgs.ConfirmationCode(booking.Id);

        return ToolRunResult.Stage(new StagedActionDraft
        {
            ActionTitle = $"Settle Payment for {conf} (৳{amount:N0})",
            ImpactSummary = $"Records a ৳{amount:N0} {method} FolioPayment and Finance Income transaction for {booking.GuestName} (Room #{booking.Room?.RoomNumber ?? 0}).",
            IsDestructive = false,
            Details =
            [
                new() { Label = "Booking", Value = $"{conf} · {booking.GuestName}" },
                new() { Label = "Current Balance Due", Value = $"৳{balanceDue:N0} BDT" },
                new() { Label = "Payment Amount", Value = $"৳{amount:N0} BDT" },
                new() { Label = "Method", Value = method }
            ]
        });
    }

    private async Task<ToolRunResult> ExecuteSettlePaymentAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!CanManageBilling(caller)) return ToolRunResult.Fail("Forbidden.");

        var booking = await ChatToolArgs.ResolveBookingAsync(_db, ChatToolArgs.GetString(args, "bookingIdOrConfirmation"), true, ct);
        if (booking is null) return ToolRunResult.Fail("Reservation not found.");

        var unsettledOrders = await _db.RoomServiceOrders
            .Where(o => o.BookingId == booking.Id && o.PaymentStatus == "RoomCharge" && o.Status != "Cancelled")
            .ToListAsync(ct);
        var balanceDue = ChatToolArgs.ComputeBalanceDue(booking, unsettledOrders.Sum(o => o.TotalAmount));
        var amount = ChatToolArgs.GetDecimal(args, "amount") ?? balanceDue;
        if (amount <= 0m) return ToolRunResult.Fail("No positive payment amount.");

        var method = ChatToolArgs.GetString(args, "paymentMethod") ?? "Cash";
        var txnRef = "CASHIER-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

        booking.PaymentMethod = method;
        booking.TransactionId = txnRef;
        booking.UpdatedAt = DateTime.UtcNow;
        if (amount >= balanceDue)
        {
            booking.PaidAt ??= DateTime.UtcNow;
            foreach (var o in unsettledOrders)
            {
                o.PaymentStatus = "Paid";
                o.PaymentMethod = method;
            }
        }

        _db.FolioPayments.Add(new FolioPayment
        {
            BookingId = booking.Id,
            TransactionType = "Payment",
            PaymentMethod = method,
            Amount = amount,
            ReferenceNumber = txnRef,
            Notes = ChatToolArgs.GetString(args, "note") ?? "Settled via AI Assistant",
            ProcessedByUserId = caller.UserId,
            PaidAt = DateTime.UtcNow
        });

        _db.FinanceTransactions.Add(new FinanceTransaction
        {
            Type = "Income",
            Category = "RoomBooking",
            Title = $"Cashier Payment: Room #{booking.Room?.RoomNumber ?? 0} ({booking.GuestName})",
            Description = $"Folio settlement Ref {txnRef}",
            Amount = amount,
            PaymentMethod = method,
            ReferenceType = "Booking",
            ReferenceId = booking.Id.ToString(),
            RecordedByUserId = caller.UserId,
            TransactionDate = DateTime.UtcNow
        });

        await _db.SaveChangesAsync(ct);
        var conf = ChatToolArgs.ConfirmationCode(booking.Id);
        await _audit.LogAsync("ChatbotSettlePayment", "Finance", "Booking", booking.Id.ToString(),
            $"Settled ৳{amount:N0} ({method}) for {conf}");

        await _hub.Clients.Group(DashboardHub.GroupName).SendAsync("DashboardUpdated", new { type = "finance" }, ct);

        return ToolRunResult.Success(new
        {
            confirmationNumber = conf,
            referenceNumber = txnRef,
            settledAmountBdt = amount,
            method,
            message = $"Recorded ৳{amount:N0} ({method}) payment for {conf} (Ref: {txnRef})."
        }, [new ChatLinkSuggestion { Label = "Cashier Ledger", Href = "/pms/front-desk/cashier" }]);
    }

    private async Task<ToolRunResult> StageAddFolioChargeAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!CanManageBilling(caller)) return ToolRunResult.Fail("Access denied for Folio Charges.");

        var booking = await ChatToolArgs.ResolveBookingAsync(_db, ChatToolArgs.GetString(args, "bookingIdOrConfirmation"), true, ct);
        if (booking is null) return ToolRunResult.Fail("Booking not found.");

        var desc = ChatToolArgs.GetString(args, "description");
        var amount = ChatToolArgs.GetDecimal(args, "amount") ?? 0m;
        var cat = ChatToolArgs.GetString(args, "category") ?? "Incidental";
        if (string.IsNullOrWhiteSpace(desc) || amount <= 0m) return ToolRunResult.Fail("Valid description and positive amount are required.");

        var conf = ChatToolArgs.ConfirmationCode(booking.Id);
        return ToolRunResult.Stage(new StagedActionDraft
        {
            ActionTitle = $"Add Folio Charge to {conf} (৳{amount:N0})",
            ImpactSummary = $"Posts a ৳{amount:N0} '{cat}' charge ({desc}) to {booking.GuestName}'s folio.",
            IsDestructive = false,
            Details =
            [
                new() { Label = "Booking", Value = $"{conf} · Room #{booking.Room?.RoomNumber ?? 0}" },
                new() { Label = "Category", Value = cat },
                new() { Label = "Description", Value = desc },
                new() { Label = "Amount", Value = $"৳{amount:N0} BDT" }
            ]
        });
    }

    private async Task<ToolRunResult> ExecuteAddFolioChargeAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!CanManageBilling(caller)) return ToolRunResult.Fail("Forbidden.");

        var booking = await ChatToolArgs.ResolveBookingAsync(_db, ChatToolArgs.GetString(args, "bookingIdOrConfirmation"), true, ct);
        if (booking is null) return ToolRunResult.Fail("Booking not found.");

        var desc = ChatToolArgs.GetString(args, "description") ?? "Incidental Charge";
        var amount = ChatToolArgs.GetDecimal(args, "amount") ?? 0m;
        var cat = ChatToolArgs.GetString(args, "category") ?? "Incidental";

        _db.FolioCharges.Add(new FolioCharge
        {
            BookingId = booking.Id,
            Description = desc,
            Category = cat,
            Quantity = 1,
            UnitPrice = amount,
            Amount = amount,
            PostedByUserId = caller.UserId,
            ChargeDate = DateTime.UtcNow
        });

        await _db.SaveChangesAsync(ct);
        var conf = ChatToolArgs.ConfirmationCode(booking.Id);
        await _audit.LogAsync("ChatbotAddFolioCharge", "Billing", "Booking", booking.Id.ToString(),
            $"Added ৳{amount:N0} {cat} charge ('{desc}') to {conf}");

        return ToolRunResult.Success(new
        {
            confirmationNumber = conf,
            description = desc,
            amountBdt = amount,
            message = $"Added ৳{amount:N0} charge '{desc}' to folio {conf}."
        }, [new ChatLinkSuggestion { Label = "Open Guest Folios", Href = "/pms/billing" }]);
    }

    private async Task<ToolRunResult> StageCancelStaffAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!CanManageFrontDeskAdminActions(caller)) return ToolRunResult.Fail("Only FrontDeskManager or Admins can cancel reservations.");

        var booking = await ChatToolArgs.ResolveBookingAsync(_db, ChatToolArgs.GetString(args, "bookingIdOrConfirmation"), true, ct);
        if (booking is null) return ToolRunResult.Fail("Reservation not found.");
        if (booking.Status is BookingStatus.Completed or BookingStatus.Cancelled)
            return ToolRunResult.Fail($"Reservation is already '{booking.Status}'.");

        var policy = ChatToolArgs.ComputeCancellation(booking);
        var conf = ChatToolArgs.ConfirmationCode(booking.Id);

        return ToolRunResult.Stage(new StagedActionDraft
        {
            ActionTitle = $"Cancel Reservation {conf} ({booking.GuestName})",
            ImpactSummary = $"Cancels reservation {conf} for Room #{booking.Room?.RoomNumber ?? 0}. {policy.PolicyNote}",
            IsDestructive = true,
            Details =
            [
                new() { Label = "Guest", Value = booking.GuestName },
                new() { Label = "Confirmation", Value = conf },
                new() { Label = "Refund", Value = $"{policy.RefundPercentage:0}% (৳{policy.RefundAmount:N0})" }
            ]
        });
    }

    private async Task<ToolRunResult> ExecuteCancelStaffAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!CanManageFrontDeskAdminActions(caller)) return ToolRunResult.Fail("Forbidden.");

        var booking = await ChatToolArgs.ResolveBookingAsync(_db, ChatToolArgs.GetString(args, "bookingIdOrConfirmation"), true, ct);
        if (booking is null) return ToolRunResult.Fail("Reservation not found.");
        if (booking.Status is BookingStatus.Completed or BookingStatus.Cancelled)
            return ToolRunResult.Fail("Cannot cancel.");

        var policy = ChatToolArgs.ComputeCancellation(booking);
        var oldStatus = booking.Status;
        booking.Status = BookingStatus.Cancelled;
        booking.UpdatedAt = DateTime.UtcNow;

        if (oldStatus == BookingStatus.CheckedIn && booking.Room != null)
        {
            booking.Room.Status = Statuses.Cleaning;
        }

        if (policy.IsPaid && policy.RefundAmount > 0m)
        {
            _db.FolioPayments.Add(new FolioPayment
            {
                BookingId = booking.Id,
                TransactionType = "Refund",
                PaymentMethod = booking.PaymentMethod ?? "Cash",
                Amount = policy.RefundAmount,
                ReferenceNumber = "REF-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant(),
                Notes = policy.PolicyNote,
                ProcessedByUserId = caller.UserId,
                PaidAt = DateTime.UtcNow
            });
            _db.FinanceTransactions.Add(new FinanceTransaction
            {
                Type = "Expense",
                Category = "Refund",
                Title = $"Cancellation Refund: Room #{booking.Room?.RoomNumber ?? 0} ({booking.GuestName})",
                Amount = policy.RefundAmount,
                PaymentMethod = booking.PaymentMethod ?? "Cash",
                ReferenceType = "Booking",
                ReferenceId = booking.Id.ToString(),
                RecordedByUserId = caller.UserId,
                TransactionDate = DateTime.UtcNow
            });
        }

        await _db.SaveChangesAsync(ct);
        await _loyalty.RefundPointsForBookingAsync(booking, "Reservation cancelled by Front Desk", caller.UserId, ct);

        var conf = ChatToolArgs.ConfirmationCode(booking.Id);
        await _audit.LogAsync("ChatbotStaffCancelBooking", "Reservations", "Booking", booking.Id.ToString(),
            $"Staff cancelled {conf} (Refund: ৳{policy.RefundAmount:N0})");

        return ToolRunResult.Success(new
        {
            confirmationNumber = conf,
            policy.RefundPercentage,
            policy.RefundAmount,
            message = $"Reservation {conf} cancelled."
        }, [new ChatLinkSuggestion { Label = "Reservations", Href = "/pms/reservations" }]);
    }

    private async Task<ToolRunResult> StageAdjustLoyaltyAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!CanManageFrontDeskAdminActions(caller)) return ToolRunResult.Fail("Access denied for Loyalty Adjustments.");

        var targetKey = ChatToolArgs.GetString(args, "guestEmailOrUserId");
        var delta = ChatToolArgs.GetInt(args, "pointsDelta") ?? 0;
        var reason = ChatToolArgs.GetString(args, "reason") ?? "Goodwill adjustment";
        var enableVip = ChatToolArgs.GetBool(args, "enableVipOverride");

        var user = string.IsNullOrWhiteSpace(targetKey)
            ? null
            : (await _userManager.FindByEmailAsync(targetKey) ?? await _userManager.FindByIdAsync(targetKey));

        if (user is null) return ToolRunResult.Fail("Guest account not found.");

        var isAdmin = caller.PmsContext!.IsAdmin;
        var settings = await _loyalty.GetProgramSettingsAsync(ct);

        if (!isAdmin)
        {
            if (delta < 0) return ToolRunResult.Fail("FrontDeskManager cannot deduct points; only positive goodwill bonus is permitted.");
            if (delta > settings.FrontDeskGoodwillCap)
                return ToolRunResult.Fail($"FrontDeskManager goodwill points cannot exceed cap (+{settings.FrontDeskGoodwillCap}).");
            if (enableVip == false)
                return ToolRunResult.Fail("FrontDeskManager cannot remove VIP override.");
        }

        return ToolRunResult.Stage(new StagedActionDraft
        {
            ActionTitle = $"Adjust Loyalty Points for {user.FullName}",
            ImpactSummary = $"Applies {(delta >= 0 ? "+" : "")}{delta} points to {user.FullName} ({user.Email}). Reason: {reason}.",
            IsDestructive = delta < 0,
            Details =
            [
                new() { Label = "Guest", Value = $"{user.FullName} ({user.Email})" },
                new() { Label = "Points Change", Value = $"{(delta >= 0 ? "+" : "")}{delta}" },
                new() { Label = "Reason", Value = reason }
            ]
        });
    }

    private async Task<ToolRunResult> ExecuteAdjustLoyaltyAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!CanManageFrontDeskAdminActions(caller) || caller.UserId is null) return ToolRunResult.Fail("Forbidden.");

        var targetKey = ChatToolArgs.GetString(args, "guestEmailOrUserId") ?? string.Empty;
        var user = await _userManager.FindByEmailAsync(targetKey) ?? await _userManager.FindByIdAsync(targetKey);
        if (user is null) return ToolRunResult.Fail("Guest not found.");

        var delta = ChatToolArgs.GetInt(args, "pointsDelta") ?? 0;
        var reason = ChatToolArgs.GetString(args, "reason") ?? "Goodwill adjustment";
        var enableVip = ChatToolArgs.GetBool(args, "enableVipOverride");

        try
        {
            var (profile, _) = await _loyalty.AdjustGuestLoyaltyAsync(
                user.Id,
                new AdjustGuestLoyaltyRequestDto
                {
                    PointsDelta = delta,
                    Reason = reason,
                    IsVipOverride = enableVip
                },
                caller.UserId,
                caller.PmsContext!.IsAdmin,
                ct);

            await _audit.LogAsync("ChatbotLoyaltyAdjustment", "Loyalty", "UserProfile", user.Id,
                $"Adjusted loyalty points for {user.Email} by {delta} ({reason})");

            return ToolRunResult.Success(new
            {
                guest = user.FullName,
                newPointsBalance = profile.LoyaltyPoints,
                tier = profile.LoyaltyTier,
                message = $"Updated {user.FullName}'s points to {profile.LoyaltyPoints} ({profile.LoyaltyTier})."
            }, [new ChatLinkSuggestion { Label = "VIP Loyalty Console", Href = "/pms/guests/vip" }]);
        }
        catch (Exception ex)
        {
            return ToolRunResult.Fail(ex.Message);
        }
    }
}
