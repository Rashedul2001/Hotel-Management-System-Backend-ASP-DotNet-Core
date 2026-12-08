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

public sealed class PublicAndGuestToolHandlers(
    ApplicationDbContext db,
    UserManager<ApplicationUser> userManager,
    IHotelSettingsService hotelSettingsService,
    ILoyaltyService loyaltyService,
    ISSLCommerzService sslCommerzService,
    IAuditService auditService,
    INotificationDispatcher notificationDispatcher,
    IEmailService emailService,
    IHubContext<DashboardHub> hubContext)
{
    private readonly ApplicationDbContext _db = db;
    private readonly UserManager<ApplicationUser> _userManager = userManager;
    private readonly IHotelSettingsService _hotelSettings = hotelSettingsService;
    private readonly ILoyaltyService _loyalty = loyaltyService;
    private readonly ISSLCommerzService _sslCommerz = sslCommerzService;
    private readonly IAuditService _audit = auditService;
    private readonly INotificationDispatcher _notifications = notificationDispatcher;
    private readonly IEmailService _emailService = emailService;
    private readonly IHubContext<DashboardHub> _hub = hubContext;

    public async Task<ToolRunResult> HandleReadAsync(
        string toolName,
        JsonElement args,
        ChatCallerIdentity caller,
        CancellationToken ct)
    {
        return toolName switch
        {
            ChatToolNames.GetHotelInfoAndContacts => await GetHotelInfoAsync(ct),
            ChatToolNames.SearchHotelKnowledge => await SearchKnowledgeAsync(args, caller, ct),
            ChatToolNames.SearchRoomsAndAvailability => await SearchRoomsAsync(args, ct),
            ChatToolNames.GetDiningMenuAndOffers => await GetDiningAndOffersAsync(args, ct),
            ChatToolNames.GetMyBookingsAndFolio => await GetMyBookingsAsync(args, caller, ct),
            ChatToolNames.GetMyLoyaltyAndProfile => await GetMyLoyaltyAsync(caller, ct),
            ChatToolNames.GetMyStaffTasksAndHr => await GetMyStaffTasksAndHrAsync(args, caller, ct),
            _ => ToolRunResult.Fail($"Unsupported read tool '{toolName}'.")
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
            ChatToolNames.SubmitContactInquiry => StageContactInquiry(args, caller),
            ChatToolNames.PrepareRoomBookingHold => await StageRoomBookingAsync(args, caller, ct),
            ChatToolNames.CancelMyBooking => await StageCancelMyBookingAsync(args, caller, ct),
            ChatToolNames.PlaceInRoomDiningOrder => await StageInRoomDiningAsync(args, caller, ct),
            ChatToolNames.SubmitGuestServiceRequest => await StageGuestServiceRequestAsync(args, caller, ct),
            ChatToolNames.UpdateMyTaskStatus => await StageUpdateTaskStatusAsync(args, caller, ct),
            ChatToolNames.MarkMyNotificationsRead => await StageMarkNotificationsReadAsync(caller, ct),
            _ => ToolRunResult.Fail($"Unsupported mutating tool '{toolName}'.")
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
            ChatToolNames.SubmitContactInquiry => await ExecuteContactInquiryAsync(args, caller, ct),
            ChatToolNames.PrepareRoomBookingHold => await ExecuteRoomBookingAsync(args, caller, ct),
            ChatToolNames.CancelMyBooking => await ExecuteCancelMyBookingAsync(args, caller, ct),
            ChatToolNames.PlaceInRoomDiningOrder => await ExecuteInRoomDiningAsync(args, caller, ct),
            ChatToolNames.SubmitGuestServiceRequest => await ExecuteGuestServiceRequestAsync(args, caller, ct),
            ChatToolNames.UpdateMyTaskStatus => await ExecuteUpdateTaskStatusAsync(args, caller, ct),
            ChatToolNames.MarkMyNotificationsRead => await ExecuteMarkNotificationsReadAsync(caller, ct),
            _ => ToolRunResult.Fail($"Unsupported mutating tool '{toolName}'.")
        };
    }

    // -------------------------------------------------------------------------
    // READ HANDLERS
    // -------------------------------------------------------------------------

    private async Task<ToolRunResult> GetHotelInfoAsync(CancellationToken ct)
    {
        var s = await _hotelSettings.GetHotelSettingsAsync(ct);
        return ToolRunResult.Success(new
        {
            s.HotelName,
            s.Tagline,
            s.Address,
            s.Phone,
            s.Email,
            s.CheckInTime,
            s.CheckOutTime,
            s.Currency,
            s.FrontDeskPhone,
            s.FrontDeskEmail,
            s.FrontDeskHours,
            s.ConciergeHours,
            s.DirectDepartments,
            s.SocialLinks
        }, [
            new ChatLinkSuggestion { Label = "Contact Concierge", Href = "/contact" },
            new ChatLinkSuggestion { Label = "Explore Rooms", Href = "/rooms" }
        ]);
    }

    private async Task<ToolRunResult> SearchKnowledgeAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        var query = ChatToolArgs.GetString(args, "query")?.ToLowerInvariant();
        var entryType = ChatToolArgs.GetString(args, "entryType");

        var baseQuery = _db.HotelKnowledgeEntries
            .AsNoTracking()
            .Where(k => k.IsPublished);

        // Visitors & Guests ONLY see Public entries; PMS employees also see Staff SOPs
        if (!caller.IsPmsUser)
        {
            baseQuery = baseQuery.Where(k => k.Audience == "Public");
        }

        var allAllowed = await baseQuery
            .OrderBy(k => k.DisplayOrder)
            .ThenBy(k => k.Id)
            .ToListAsync(ct);

        var scoped = !string.IsNullOrWhiteSpace(entryType)
            ? allAllowed.Where(k => k.EntryType.Equals(entryType, StringComparison.OrdinalIgnoreCase)).ToList()
            : allAllowed;

        List<HotelKnowledgeEntry> results = scoped;
        if (!string.IsNullOrWhiteSpace(query))
        {
            var terms = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            List<HotelKnowledgeEntry> Rank(IEnumerable<HotelKnowledgeEntry> pool) => pool
                .Select(item =>
                {
                    var haystack = $"{item.EntryType} {item.Category} {item.Title} {item.Summary} {item.Content}".ToLowerInvariant();
                    var score = terms.Count(t => haystack.Contains(t));
                    return (item, score);
                })
                .Where(x => x.score > 0)
                .OrderByDescending(x => x.score)
                .Take(10)
                .Select(x => x.item)
                .ToList();

            var matched = Rank(scoped);
            // If entryType narrowed out valid FAQs/Terms (e.g., searching "Policy" for cancellation), broaden cleanly across allowed entries
            if (matched.Count == 0 && scoped.Count != allAllowed.Count)
            {
                matched = Rank(allAllowed);
            }
            if (matched.Count > 0)
            {
                results = matched;
            }
        }
        else if (results.Count == 0)
        {
            results = allAllowed;
        }

        return ToolRunResult.Success(results.Take(12).Select(k => new
        {
            k.Id,
            k.EntryType,
            k.Category,
            k.Title,
            k.Summary,
            k.Content,
            k.Audience
        }), [
            new ChatLinkSuggestion { Label = "View FAQs", Href = "/faq" },
            new ChatLinkSuggestion { Label = "Terms & Refunds", Href = "/terms" },
            new ChatLinkSuggestion { Label = "Privacy Policy", Href = "/privacy" }
        ]);
    }

    private async Task<ToolRunResult> SearchRoomsAsync(JsonElement args, CancellationToken ct)
    {
        var checkInStr = ChatToolArgs.GetString(args, "checkInDate");
        var checkOutStr = ChatToolArgs.GetString(args, "checkOutDate");
        var guests = ChatToolArgs.GetInt(args, "guests");
        var category = ChatToolArgs.GetString(args, "category");
        var maxPrice = ChatToolArgs.GetInt(args, "maxPrice");
        var keyword = ChatToolArgs.GetString(args, "query");

        DateOnly checkIn = default, checkOut = default;
        bool hasDates = ChatToolArgs.TryParseDateOnly(checkInStr, out checkIn) &&
                        ChatToolArgs.TryParseDateOnly(checkOutStr, out checkOut) &&
                        checkOut > checkIn;

        HashSet<Guid> busyRoomIds = [];
        if (hasDates)
        {
            var nowUtc = DateTime.UtcNow;
            var conflicts = await _db.Bookings
                .AsNoTracking()
                .Where(b => checkIn < b.CheckOutDate &&
                            checkOut > b.CheckInDate &&
                            (b.Status == BookingStatus.Confirmed ||
                             b.Status == BookingStatus.CheckedIn ||
                             (b.Status == BookingStatus.PendingPayment && b.PaymentExpiresAt > nowUtc)))
                .Select(b => b.RoomId)
                .Distinct()
                .ToListAsync(ct);

            busyRoomIds = conflicts.ToHashSet();
        }

        var query = _db.Rooms
            .AsNoTracking()
            .Include(r => r.Amenities)
            .Where(r => r.Status != Statuses.Maintenance && r.Status != Statuses.Blocked);

        if (!string.IsNullOrWhiteSpace(category))
        {
            var cat = category.ToLower();
            query = query.Where(r => r.Category.ToLower().Contains(cat));
        }
        if (guests.HasValue && guests.Value > 0)
        {
            query = query.Where(r => r.Capacity >= guests.Value);
        }
        if (maxPrice.HasValue && maxPrice.Value > 0)
        {
            query = query.Where(r => r.Price <= maxPrice.Value);
        }
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var kw = keyword.ToLower();
            query = query.Where(r =>
                r.Name.ToLower().Contains(kw) ||
                r.Category.ToLower().Contains(kw) ||
                r.RoomNumber.ToString().Contains(kw) ||
                r.Description.ToLower().Contains(kw));
        }

        var rooms = await query
            .OrderBy(r => r.Price)
            .ToListAsync(ct);

        if (hasDates)
        {
            rooms = rooms.Where(r => !busyRoomIds.Contains(r.Id)).ToList();
        }

        var now = DateTime.UtcNow;
        var activeOffers = await _db.Offers
            .AsNoTracking()
            .Where(o => o.IsActive && (o.StartDate == null || o.StartDate <= now) && (o.ValidUntil == null || o.ValidUntil >= now))
            .ToListAsync(ct);

        var nights = hasDates ? Math.Max(1, checkOut.DayNumber - checkIn.DayNumber) : 1;
        var topRooms = rooms.Take(10).Select(r =>
        {
            var offer = activeOffers.FirstOrDefault(o => o.RoomId == r.Id) ??
                        activeOffers.FirstOrDefault(o => string.Equals(o.Category, r.Category, StringComparison.OrdinalIgnoreCase));
            var pct = offer?.DiscountPercentage ?? 0;
            var estimatedSubtotal = r.Price * nights;
            var estimatedTotal = pct > 0
                ? (int)Math.Round(estimatedSubtotal * (1m - pct / 100m))
                : estimatedSubtotal;

            var qs = hasDates
                ? $"?checkIn={checkIn:yyyy-MM-dd}&checkOut={checkOut:yyyy-MM-dd}&guests={guests ?? 1}"
                : string.Empty;

            return new
            {
                r.Id,
                r.RoomNumber,
                r.Name,
                r.Category,
                r.Floor,
                r.Status,
                NightlyPriceBdt = r.Price,
                Nights = nights,
                OfferTitle = offer?.Title,
                OfferDiscountPct = pct,
                EstimatedTotalBdt = estimatedTotal,
                r.Capacity,
                r.BedCount,
                r.BedType,
                SizeSqFt = r.Size,
                r.AverageRating,
                Amenities = r.Amenities.Select(a => a.Name).Take(6).ToList(),
                RoomUrl = $"/rooms/{r.Id}{qs}"
            };
        }).ToList();

        var links = new List<ChatLinkSuggestion>
        {
            new()
            {
                Label = hasDates ? $"Browse Rooms ({checkIn:MMM dd}–{checkOut:MMM dd})" : "Browse All Rooms",
                Href = hasDates
                    ? $"/rooms?checkIn={checkIn:yyyy-MM-dd}&checkOut={checkOut:yyyy-MM-dd}&guests={guests ?? 1}"
                    : "/rooms"
            }
        };

        foreach (var rm in topRooms.Take(2))
        {
            links.Add(new ChatLinkSuggestion { Label = $"View Room #{rm.RoomNumber}", Href = rm.RoomUrl });
        }

        return ToolRunResult.Success(new
        {
            datesChecked = hasDates ? $"{checkIn:yyyy-MM-dd} to {checkOut:yyyy-MM-dd} ({nights} nights)" : "Any dates (live catalog)",
            totalMatchingRooms = rooms.Count,
            rooms = topRooms
        }, links);
    }

    private async Task<ToolRunResult> GetDiningAndOffersAsync(JsonElement args, CancellationToken ct)
    {
        var category = ChatToolArgs.GetString(args, "category");
        var search = ChatToolArgs.GetString(args, "search");
        var vegOnly = ChatToolArgs.GetBool(args, "vegetarianOnly") ?? false;

        var foodQuery = _db.FoodItems.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(category))
        {
            var cat = category.ToLower();
            foodQuery = foodQuery.Where(f => f.Category.ToLower().Contains(cat));
        }
        if (vegOnly)
        {
            foodQuery = foodQuery.Where(f => f.IsVegetarian);
        }
        if (!string.IsNullOrWhiteSpace(search))
        {
            var kw = search.ToLower();
            foodQuery = foodQuery.Where(f =>
                f.Name.ToLower().Contains(kw) ||
                f.Description.ToLower().Contains(kw) ||
                f.Category.ToLower().Contains(kw) ||
                f.SubCategory.ToLower().Contains(kw));
        }

        var dishes = await foodQuery
            .OrderByDescending(f => f.IsAvailable)
            .ThenBy(f => f.Category)
            .ThenBy(f => f.Price)
            .Take(20)
            .Select(f => new
            {
                f.Id,
                f.Name,
                f.Category,
                f.SubCategory,
                PriceBdt = f.Price,
                f.IsAvailable,
                f.IsVegetarian,
                f.IsSpicy,
                f.PreparationTimeMinutes,
                f.Description
            })
            .ToListAsync(ct);

        var now = DateTime.UtcNow;
        var offers = await _db.Offers
            .AsNoTracking()
            .Where(o => o.IsActive && (o.StartDate == null || o.StartDate <= now) && (o.ValidUntil == null || o.ValidUntil >= now))
            .OrderByDescending(o => o.DiscountPercentage)
            .Take(10)
            .Select(o => new
            {
                o.Id,
                o.Title,
                o.Description,
                o.Discount,
                o.DiscountPercentage,
                o.Category,
                o.ValidUntil
            })
            .ToListAsync(ct);

        return ToolRunResult.Success(new
        {
            menuCount = dishes.Count,
            dishes,
            activeOffersCount = offers.Count,
            activeOffers = offers
        }, [
            new ChatLinkSuggestion { Label = "Dining Menu", Href = "/dining" },
            new ChatLinkSuggestion { Label = "Seasonal Offers", Href = "/offers" }
        ]);
    }

    private async Task<ToolRunResult> GetMyBookingsAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!caller.IsAuthenticated || string.IsNullOrWhiteSpace(caller.UserId))
        {
            return ToolRunResult.Fail("Please sign in to view your bookings.");
        }

        var statusFilter = ChatToolArgs.GetString(args, "status")?.ToLowerInvariant();
        var bookingIdFilter = ChatToolArgs.GetString(args, "bookingId");

        var query = _db.Bookings
            .AsNoTracking()
            .Include(b => b.Room)
            .Include(b => b.FolioCharges)
            .Include(b => b.FolioPayments)
            .Where(b => b.UserId == caller.UserId);

        if (Guid.TryParse(bookingIdFilter, out var bGuid))
        {
            query = query.Where(b => b.Id == bGuid);
        }

        var bookings = await query
            .OrderByDescending(b => b.CreatedAt)
            .Take(25)
            .ToListAsync(ct);

        if (!string.IsNullOrWhiteSpace(statusFilter))
        {
            bookings = bookings
                .Where(b => b.Status.ToString().Equals(statusFilter.Replace("-", ""), StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        var bookingIds = bookings.Select(b => b.Id).ToList();
        var rsChargesByBooking = await _db.RoomServiceOrders
            .AsNoTracking()
            .Where(o => o.BookingId.HasValue && bookingIds.Contains(o.BookingId.Value) &&
                        o.PaymentStatus == "RoomCharge" && o.Status != "Cancelled")
            .GroupBy(o => o.BookingId!.Value)
            .ToDictionaryAsync(g => g.Key, g => g.Sum(x => x.TotalAmount), ct);

        var items = bookings.Select(b =>
        {
            var rsCharge = rsChargesByBooking.GetValueOrDefault(b.Id, 0m);
            var balanceDue = ChatToolArgs.ComputeBalanceDue(b, rsCharge);
            var cancelPolicy = ChatToolArgs.ComputeCancellation(b);

            return new
            {
                b.Id,
                ConfirmationNumber = ChatToolArgs.ConfirmationCode(b.Id),
                RoomNumber = b.Room?.RoomNumber,
                RoomName = b.Room?.Name ?? "Room",
                RoomCategory = b.Room?.Category,
                b.CheckInDate,
                b.CheckOutDate,
                Status = b.Status.ToString(),
                TotalPriceBdt = b.TotalPrice,
                RoomServiceChargesBdt = rsCharge,
                IncidentalChargesBdt = b.FolioCharges.Sum(c => c.Amount),
                BalanceDueBdt = balanceDue,
                CanSelfCancel = b.Status != BookingStatus.CheckedIn && b.Status != BookingStatus.Completed && b.Status != BookingStatus.Cancelled,
                CancellationQuote = b.Status != BookingStatus.Completed && b.Status != BookingStatus.Cancelled
                    ? new { cancelPolicy.DaysBeforeCheckIn, cancelPolicy.RefundPercentage, cancelPolicy.RefundAmount, cancelPolicy.PolicyNote }
                    : null,
                DetailUrl = $"/bookings/{b.Id}"
            };
        }).ToList();

        var links = new List<ChatLinkSuggestion> { new() { Label = "My Bookings", Href = "/bookings" } };
        if (items.Count > 0)
        {
            links.Add(new ChatLinkSuggestion { Label = $"Open {items[0].ConfirmationNumber}", Href = items[0].DetailUrl });
        }

        return ToolRunResult.Success(new { count = items.Count, bookings = items }, links);
    }

    private async Task<ToolRunResult> GetMyLoyaltyAsync(ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!caller.IsAuthenticated || string.IsNullOrWhiteSpace(caller.UserId))
        {
            return ToolRunResult.Fail("Please sign in to view your loyalty and profile summary.");
        }

        var summary = await _loyalty.GetMemberSummaryAsync(caller.UserId, ct);
        var ledger = await _loyalty.GetUserTransactionsAsync(caller.UserId, 8, ct);
        var today = ChatToolArgs.TodayBd();

        var activeStay = await _db.Bookings
            .AsNoTracking()
            .Include(b => b.Room)
            .Where(b => b.UserId == caller.UserId &&
                        b.Status == BookingStatus.CheckedIn &&
                        b.CheckInDate <= today && b.CheckOutDate >= today)
            .OrderByDescending(b => b.CheckInDate)
            .Select(b => new
            {
                b.Id,
                ConfirmationNumber = ChatToolArgs.ConfirmationCode(b.Id),
                RoomNumber = b.Room != null ? b.Room.RoomNumber : 0,
                RoomName = b.Room != null ? b.Room.Name : "Room",
                b.CheckOutDate
            })
            .FirstOrDefaultAsync(ct);

        var unreadNotifs = await _db.Notifications
            .AsNoTracking()
            .CountAsync(n => n.UserId == caller.UserId && !n.IsRead, ct);

        return ToolRunResult.Success(new
        {
            loyalty = summary,
            recentLoyaltyTransactions = ledger,
            hasActiveCheckedInStay = activeStay is not null,
            activeStay,
            unreadNotificationsCount = unreadNotifs
        }, [
            new ChatLinkSuggestion { Label = "My Profile & Loyalty", Href = "/profile" },
            new ChatLinkSuggestion
            {
                Label = activeStay is not null ? "Order In-Room Dining" : "Explore Rooms",
                Href = activeStay is not null ? "/dining/in-room" : "/rooms"
            }
        ]);
    }

    private async Task<ToolRunResult> GetMyStaffTasksAndHrAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!caller.IsPmsUser || string.IsNullOrWhiteSpace(caller.UserId))
        {
            return ToolRunResult.Fail("Only PMS employees can access staff tasks and HR records.");
        }

        var includePayslips = ChatToolArgs.GetBool(args, "includePayslips") ?? true;

        var tasks = await _db.StaffTasks
            .AsNoTracking()
            .Where(t => t.AssignedToUserId == caller.UserId)
            .OrderBy(t => t.Status == "Done" || t.Status == "Cancelled" ? 1 : 0)
            .ThenByDescending(t => t.CreatedAt)
            .Take(20)
            .Select(t => new
            {
                t.Id,
                t.Title,
                t.Category,
                t.Priority,
                t.Status,
                t.DueAt,
                t.Description
            })
            .ToListAsync(ct);

        var staff = await _db.StaffMembers
            .AsNoTracking()
            .Include(s => s.Department)
            .Include(s => s.Designation)
            .FirstOrDefaultAsync(s => s.UserId == caller.UserId, ct);

        object? payslips = null;
        if (includePayslips && staff is not null)
        {
            payslips = await _db.SalaryPayments
                .AsNoTracking()
                .Where(sp => sp.StaffMemberId == staff.Id || sp.UserId == caller.UserId)
                .OrderByDescending(sp => sp.PayPeriod)
                .Take(6)
                .Select(sp => new
                {
                    sp.PayPeriod,
                    sp.BaseSalary,
                    sp.Bonus,
                    sp.Deductions,
                    sp.NetAmount,
                    sp.PaymentMethod,
                    sp.Status,
                    sp.PaidAt
                })
                .ToListAsync(ct);
        }

        var unreadNotifs = await _db.Notifications
            .AsNoTracking()
            .Where(n => !n.IsRead && (n.UserId == caller.UserId || n.TargetRole == "Staff" || n.TargetRole == "All"))
            .OrderByDescending(n => n.CreatedAt)
            .Take(10)
            .Select(n => new { n.Id, n.Title, n.Message, n.Type, n.CreatedAt })
            .ToListAsync(ct);

        return ToolRunResult.Success(new
        {
            assignedTasks = tasks,
            hrProfile = staff is null
                ? null
                : new
                {
                    staff.StaffCode,
                    staff.FullName,
                    Department = staff.Department?.Name,
                    Designation = staff.Designation?.Title,
                    staff.Shift,
                    staff.Status,
                    staff.HireDate,
                    BaseSalaryBdt = staff.Salary
                },
            recentPayslips = payslips,
            unreadNotifications = unreadNotifs
        }, [
            new ChatLinkSuggestion { Label = "My Assigned Tasks", Href = "/pms/tasks/assigned" },
            new ChatLinkSuggestion { Label = "My HR & Payslips", Href = "/pms/my-profile" },
            new ChatLinkSuggestion { Label = "Notifications", Href = "/pms/notifications" }
        ]);
    }

    // -------------------------------------------------------------------------
    // MUTATION STAGING & EXECUTION
    // -------------------------------------------------------------------------

    private static ToolRunResult StageContactInquiry(JsonElement args, ChatCallerIdentity caller)
    {
        var fullName = ChatToolArgs.GetString(args, "fullName") ?? (caller.IsAuthenticated ? caller.DisplayName : null);
        var email = ChatToolArgs.GetString(args, "email") ?? (caller.IsAuthenticated ? caller.Email : null);
        var phone = ChatToolArgs.GetString(args, "phone");
        var inquiryType = (ChatToolArgs.GetString(args, "inquiryType") ?? "general").ToLowerInvariant();
        var subject = ChatToolArgs.GetString(args, "subject");
        var message = ChatToolArgs.GetString(args, "message");

        if (string.IsNullOrWhiteSpace(fullName) || string.IsNullOrWhiteSpace(email) || !email.Contains('@'))
        {
            return ToolRunResult.Fail("Please provide your full name and a valid email address before submitting an inquiry.");
        }
        if (string.IsNullOrWhiteSpace(subject) || string.IsNullOrWhiteSpace(message))
        {
            return ToolRunResult.Fail("Subject and message are required to submit an inquiry.");
        }
        if (inquiryType is not ("general" or "reservation" or "events"))
        {
            inquiryType = "general";
        }

        return ToolRunResult.Stage(new StagedActionDraft
        {
            ActionTitle = "Submit Hotel Contact Inquiry",
            ImpactSummary = $"Creates a '{inquiryType}' inquiry from {fullName} ({email}), notifies the appropriate hotel team, and sends a confirmation email.",
            IsDestructive = false,
            Details =
            [
                new() { Label = "Sender", Value = $"{fullName} ({email})" },
                new() { Label = "Inquiry Type", Value = inquiryType },
                new() { Label = "Subject", Value = subject },
                new() { Label = "Message", Value = message.Length > 160 ? message[..157] + "..." : message }
            ]
        });
    }

    private async Task<ToolRunResult> ExecuteContactInquiryAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        var fullName = ChatToolArgs.GetString(args, "fullName") ?? caller.DisplayName;
        var email = (ChatToolArgs.GetString(args, "email") ?? caller.Email).ToLowerInvariant();
        var phone = ChatToolArgs.GetString(args, "phone");
        var rawType = (ChatToolArgs.GetString(args, "inquiryType") ?? "general").ToLowerInvariant();
        var inquiryType = rawType is "reservation" or "events" ? rawType : "general";
        var subject = ChatToolArgs.GetString(args, "subject") ?? "Guest Inquiry";
        var message = ChatToolArgs.GetString(args, "message") ?? string.Empty;

        var contact = new ContactMessage
        {
            FullName = fullName,
            Email = email,
            Phone = phone,
            Subject = subject,
            Message = message,
            InquiryType = inquiryType,
            Status = ContactStatus.Pending,
            CreatedAt = DateTime.UtcNow
        };

        _db.ContactMessages.Add(contact);
        await _db.SaveChangesAsync(ct);

        var targetRole = inquiryType == "events"
            ? Roles.Admin
            : inquiryType == "reservation"
                ? Roles.FrontDeskManager
                : $"{Roles.Admin},{Roles.FrontDeskManager}";

        await _notifications.DispatchToStaffAsync(
            new NotificationDispatchRequest(
                Title: $"Guest Inquiry ({inquiryType}): {contact.Subject}",
                Message: $"{contact.FullName} ({contact.Email}) submitted via AI Concierge.",
                Type: "contact",
                Link: "/pms/contact-messages"
            ),
            targetRole: targetRole,
            saveToDatabase: true,
            cancellationToken: ct);

        try
        {
            await _emailService.SendContactConfirmationAsync(contact.Email, contact.FullName, contact.Subject, ct);
        }
        catch
        {
            // Email warning should not fail inquiry persistence
        }

        return ToolRunResult.Success(new
        {
            contactId = contact.Id,
            contact.InquiryType,
            contact.Subject,
            message = $"Inquiry #{contact.Id} submitted! Our {inquiryType} team has been notified."
        }, [new ChatLinkSuggestion { Label = "Contact Page", Href = "/contact" }]);
    }

    private sealed record ResolvedBookingGuestInfo(
        string GuestName,
        string GuestEmail,
        string GuestPhone,
        string GuestNidNumber,
        bool BookingForSomeoneElse,
        UserProfile? Profile
    );

    private async Task<(ResolvedBookingGuestInfo? Info, string? MissingMessage)> ResolveBookingGuestInfoAsync(
        JsonElement args,
        ApplicationUser user,
        CancellationToken ct)
    {
        var profile = await _db.UserProfiles.FirstOrDefaultAsync(p => p.UserId == user.Id, ct);
        var staff = await _db.StaffMembers.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == user.Id, ct);

        var forSomeoneElse = ChatToolArgs.GetBool(args, "bookingForSomeoneElse") ?? false;
        var argName = ChatToolArgs.GetString(args, "guestFullName");
        var argEmail = ChatToolArgs.GetString(args, "guestEmail");
        var argPhone = ChatToolArgs.GetString(args, "guestPhone");
        var argNid = ChatToolArgs.GetString(args, "guestNidNumber");

        string name;
        string email;
        string phone;
        string nid;

        if (forSomeoneElse)
        {
            name = argName ?? string.Empty;
            email = argEmail ?? string.Empty;
            phone = argPhone ?? string.Empty;
            nid = argNid ?? string.Empty;
        }
        else
        {
            name = !string.IsNullOrWhiteSpace(argName)
                ? argName
                : (!string.IsNullOrWhiteSpace(profile?.PreferredName) ? profile.PreferredName : user.FullName);

            email = !string.IsNullOrWhiteSpace(argEmail)
                ? argEmail
                : (user.Email ?? staff?.Email ?? string.Empty);

            phone = !string.IsNullOrWhiteSpace(argPhone)
                ? argPhone
                : (!string.IsNullOrWhiteSpace(user.PhoneNumber) ? user.PhoneNumber : (staff?.Phone ?? string.Empty));

            nid = !string.IsNullOrWhiteSpace(argNid)
                ? argNid
                : (!string.IsNullOrWhiteSpace(profile?.NationalId) ? profile.NationalId : (staff?.NationalId ?? string.Empty));
        }

        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(name)) missing.Add("Guest Full Name");
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@')) missing.Add("Valid Email");
        if (string.IsNullOrWhiteSpace(phone)) missing.Add("Phone Number");
        if (string.IsNullOrWhiteSpace(nid)) missing.Add("National ID (NID)");

        if (missing.Count > 0)
        {
            return (null, $"To create the reservation hold, please provide your {string.Join(" and ", missing)} (or complete the booking form directly on the Checkout page).");
        }

        return (new ResolvedBookingGuestInfo(name, email, phone, nid, forSomeoneElse, profile), null);
    }

    private async Task<ToolRunResult> StageRoomBookingAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!caller.IsAuthenticated || string.IsNullOrWhiteSpace(caller.UserId))
        {
            return ToolRunResult.Fail("Please sign in to book a room.",
                [new ChatLinkSuggestion { Label = "Explore Rooms", Href = "/rooms" }]);
        }

        var user = await _userManager.FindByIdAsync(caller.UserId);
        if (user is null) return ToolRunResult.Fail("User account not found.");

        var roomKey = ChatToolArgs.GetString(args, "roomNumberOrId");
        var checkInRaw = ChatToolArgs.GetString(args, "checkInDate");
        var checkOutRaw = ChatToolArgs.GetString(args, "checkOutDate");
        var requestedGuests = Math.Max(1, ChatToolArgs.GetInt(args, "guestsCount") ?? 1);
        var redeemPoints = Math.Max(0, ChatToolArgs.GetInt(args, "redeemPoints") ?? 0);

        if (!ChatToolArgs.TryParseDateOnly(checkInRaw, out var checkIn) ||
            !ChatToolArgs.TryParseDateOnly(checkOutRaw, out var checkOut))
        {
            return ToolRunResult.Fail("Valid checkInDate and checkOutDate (YYYY-MM-DD) are required.");
        }

        var today = ChatToolArgs.TodayBd();
        if (checkIn < today) return ToolRunResult.Fail("Check-in date cannot be in the past.");
        if (checkOut <= checkIn) return ToolRunResult.Fail("Check-out date must be after check-in date.");

        var room = await ChatToolArgs.ResolveRoomAsync(_db, roomKey, ct);
        if (room is null) return ToolRunResult.Fail("Selected room could not be found.");

        if (string.Equals(room.Status, Statuses.Maintenance, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(room.Status, Statuses.Blocked, StringComparison.OrdinalIgnoreCase))
        {
            return ToolRunResult.Fail($"Room #{room.RoomNumber} is currently in {room.Status} status and unavailable.");
        }

        var guestsCount = Math.Clamp(requestedGuests, 1, Math.Max(1, room.Capacity));
        var now = DateTime.UtcNow;
        var hasConflict = await _db.Bookings.AnyAsync(b =>
            b.RoomId == room.Id &&
            checkIn < b.CheckOutDate &&
            checkOut > b.CheckInDate &&
            (b.Status == BookingStatus.Confirmed ||
             b.Status == BookingStatus.CheckedIn ||
             (b.Status == BookingStatus.PendingPayment && b.PaymentExpiresAt > now)), ct);

        if (hasConflict)
        {
            return ToolRunResult.Fail($"Room #{room.RoomNumber} is already booked between {checkIn:yyyy-MM-dd} and {checkOut:yyyy-MM-dd}.");
        }

        var nights = Math.Max(1, checkOut.DayNumber - checkIn.DayNumber);
        var roomSubtotal = room.Price * nights;
        var activeOffer = await _db.Offers
            .AsNoTracking()
            .Where(o => o.IsActive && (o.StartDate == null || o.StartDate <= now) && (o.ValidUntil == null || o.ValidUntil >= now) &&
                        (o.RoomId == room.Id || o.Category == room.Category))
            .OrderByDescending(o => o.RoomId == room.Id ? 1 : 0)
            .ThenByDescending(o => o.DiscountPercentage)
            .FirstOrDefaultAsync(ct);

        var checkoutHref = $"/checkout?roomId={room.Id}&checkIn={checkIn:yyyy-MM-dd}&checkOut={checkOut:yyyy-MM-dd}&guests={guestsCount}" +
                           (activeOffer != null ? $"&offerId={activeOffer.Id}" : "");

        var (guestInfo, missingMsg) = await ResolveBookingGuestInfoAsync(args, user, ct);
        if (missingMsg is not null || guestInfo is null)
        {
            return ToolRunResult.Fail(missingMsg ?? "Guest contact information is incomplete.",
                [new ChatLinkSuggestion { Label = "Complete Booking at Checkout", Href = checkoutHref }]);
        }

        var quote = await _loyalty.CalculateCheckoutQuoteAsync(
            caller.UserId,
            roomSubtotal,
            activeOffer?.DiscountPercentage ?? 0,
            redeemPoints,
            ct);

        return ToolRunResult.Stage(new StagedActionDraft
        {
            ActionTitle = $"Reserve Room #{room.RoomNumber} ({room.Name})",
            ImpactSummary = $"Creates a 15-minute PendingPayment reservation hold for {guestInfo.GuestName} ({nights} night(s), totaling ৳{quote.FinalPayableTotal:N0}) and generates an SSLCommerz payment link.",
            IsDestructive = false,
            Details =
            [
                new() { Label = "Guest", Value = $"{guestInfo.GuestName} ({guestInfo.GuestPhone})" },
                new() { Label = "NID", Value = guestInfo.GuestNidNumber },
                new() { Label = "Room", Value = $"#{room.RoomNumber} · {room.Name} ({room.Category})" },
                new() { Label = "Dates", Value = $"{checkIn:dd MMM yyyy} → {checkOut:dd MMM yyyy} ({nights} nights)" },
                new() { Label = "Guests", Value = $"{guestsCount}" },
                new() { Label = "Final Total", Value = $"৳{quote.FinalPayableTotal:N0} BDT" }
            ]
        }, [new ChatLinkSuggestion { Label = "Open Full Checkout", Href = checkoutHref }]);
    }

    private async Task<ToolRunResult> ExecuteRoomBookingAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!caller.IsAuthenticated || string.IsNullOrWhiteSpace(caller.UserId))
        {
            return ToolRunResult.Fail("Please sign in to create a booking.");
        }

        var user = await _userManager.FindByIdAsync(caller.UserId);
        if (user is null) return ToolRunResult.Fail("User account not found.");

        var room = await ChatToolArgs.ResolveRoomAsync(_db, ChatToolArgs.GetString(args, "roomNumberOrId"), ct);
        if (room is null) return ToolRunResult.Fail("Room not found.");

        if (!ChatToolArgs.TryParseDateOnly(ChatToolArgs.GetString(args, "checkInDate"), out var checkIn) ||
            !ChatToolArgs.TryParseDateOnly(ChatToolArgs.GetString(args, "checkOutDate"), out var checkOut) ||
            checkOut <= checkIn)
        {
            return ToolRunResult.Fail("Invalid check-in / check-out dates.");
        }

        var now = DateTime.UtcNow;
        var hasConflict = await _db.Bookings.AnyAsync(b =>
            b.RoomId == room.Id &&
            checkIn < b.CheckOutDate &&
            checkOut > b.CheckInDate &&
            (b.Status == BookingStatus.Confirmed ||
             b.Status == BookingStatus.CheckedIn ||
             (b.Status == BookingStatus.PendingPayment && b.PaymentExpiresAt > now)), ct);
        if (hasConflict)
        {
            return ToolRunResult.Fail($"Room #{room.RoomNumber} is no longer available for those dates.");
        }

        var guestsCount = Math.Clamp(ChatToolArgs.GetInt(args, "guestsCount") ?? 1, 1, Math.Max(1, room.Capacity));
        var redeemPoints = Math.Max(0, ChatToolArgs.GetInt(args, "redeemPoints") ?? 0);
        var specialRequests = ChatToolArgs.GetString(args, "specialRequests");

        var (guestInfo, missingMsg) = await ResolveBookingGuestInfoAsync(args, user, ct);
        var checkoutUrl = $"/checkout?roomId={room.Id}&checkIn={checkIn:yyyy-MM-dd}&checkOut={checkOut:yyyy-MM-dd}&guests={guestsCount}";
        if (missingMsg is not null || guestInfo is null)
        {
            return ToolRunResult.Fail(missingMsg ?? "Guest contact information is incomplete.",
                [new ChatLinkSuggestion { Label = "Complete Booking at Checkout", Href = checkoutUrl }]);
        }

        if (!guestInfo.BookingForSomeoneElse && guestInfo.Profile is not null && string.IsNullOrWhiteSpace(guestInfo.Profile.NationalId))
        {
            guestInfo.Profile.NationalId = guestInfo.GuestNidNumber;
        }
        if (!guestInfo.BookingForSomeoneElse && string.IsNullOrWhiteSpace(user.PhoneNumber))
        {
            user.PhoneNumber = guestInfo.GuestPhone;
        }

        var nights = Math.Max(1, checkOut.DayNumber - checkIn.DayNumber);
        var subtotal = room.Price * nights;
        var activeOffer = await _db.Offers
            .AsNoTracking()
            .Where(o => o.IsActive && (o.StartDate == null || o.StartDate <= now) && (o.ValidUntil == null || o.ValidUntil >= now) &&
                        (o.RoomId == room.Id || o.Category == room.Category))
            .OrderByDescending(o => o.RoomId == room.Id ? 1 : 0)
            .ThenByDescending(o => o.DiscountPercentage)
            .FirstOrDefaultAsync(ct);

        var quote = await _loyalty.CalculateCheckoutQuoteAsync(
            user.Id,
            subtotal,
            activeOffer?.DiscountPercentage ?? 0,
            redeemPoints,
            ct);

        var finalOfferId = quote.AppliedDiscountSource == "Offer" ? activeOffer?.Id : null;
        var loyaltySavings = (quote.AppliedDiscountSource == "LoyaltyTier" ? quote.TierDiscountAmount : 0)
                             + quote.PointsDiscountAmount;

        var booking = new Booking
        {
            Id = Guid.NewGuid(),
            RoomId = room.Id,
            Room = room,
            UserId = user.Id,
            CheckInDate = checkIn,
            CheckOutDate = checkOut,
            GuestsCount = guestsCount,
            TotalPrice = quote.FinalPayableTotal,
            OfferId = finalOfferId,
            DiscountAmount = quote.AppliedDiscountAmount + quote.PointsDiscountAmount,
            LoyaltyDiscountAmount = loyaltySavings,
            PointsRedeemed = quote.PointsRedeemed,
            Status = BookingStatus.PendingPayment,
            PaymentExpiresAt = now.AddMinutes(15),
            IsBookingForSomeoneElse = guestInfo.BookingForSomeoneElse,
            GuestName = guestInfo.GuestName,
            GuestNidNumber = guestInfo.GuestNidNumber,
            GuestEmail = guestInfo.GuestEmail,
            GuestPhone = guestInfo.GuestPhone,
            SpecialRequests = specialRequests,
            PaymentMethod = "SSLCommerz",
            BookingSource = "Website",
            TransactionId = Guid.NewGuid().ToString("N"),
            CreatedAt = now,
            UpdatedAt = now
        };

        _db.Bookings.Add(booking);
        await _db.SaveChangesAsync(ct);

        if (quote.PointsRedeemed > 0)
        {
            await _loyalty.RedeemPointsForBookingAsync(booking, quote.PointsRedeemed, user.Id, ct);
        }

        string? gatewayUrl = null;
        try
        {
            var ssl = await _sslCommerz.InitiatePaymentAsync(
                booking,
                guestInfo.Profile?.Address ?? "Dhaka",
                guestInfo.Profile?.City ?? "Dhaka",
                ct);
            if (string.Equals(ssl.Status, "SUCCESS", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(ssl.GatewayPageURL))
            {
                booking.PaymentSessionKey = ssl.SessionKey;
                await _db.SaveChangesAsync(ct);
                gatewayUrl = ssl.GatewayPageURL;
            }
        }
        catch
        {
            // Fallback to /bookings/{id} where user can click Complete Payment
        }

        var conf = ChatToolArgs.ConfirmationCode(booking.Id);
        await _audit.LogAsync(
            action: "ChatbotCreateBookingHold",
            category: "Reservations",
            entityName: "Booking",
            entityId: booking.Id.ToString(),
            details: $"Created 15-min booking hold {conf} for {booking.GuestName} (Room #{room.RoomNumber}, ৳{booking.TotalPrice:N0}) via AI Concierge"
        );

        var links = new List<ChatLinkSuggestion>
        {
            new() { Label = $"View Booking {conf}", Href = $"/bookings/{booking.Id}" }
        };
        if (!string.IsNullOrWhiteSpace(gatewayUrl))
        {
            links.Insert(0, new ChatLinkSuggestion { Label = "Pay Now (SSLCommerz)", Href = gatewayUrl });
        }

        return ToolRunResult.Success(new
        {
            bookingId = booking.Id,
            confirmationNumber = conf,
            totalBdt = booking.TotalPrice,
            paymentExpiresAt = booking.PaymentExpiresAt,
            gatewayPageUrl = gatewayUrl,
            bookingUrl = $"/bookings/{booking.Id}",
            message = gatewayUrl is not null
                ? $"Reservation hold **{conf}** created for Room #{room.RoomNumber} (৳{booking.TotalPrice:N0} BDT)! Complete payment within 15 minutes using **Pay Now (SSLCommerz)** below or from your Booking page."
                : $"Reservation hold **{conf}** created for Room #{room.RoomNumber} (৳{booking.TotalPrice:N0} BDT)! Open **View Booking {conf}** below and click Complete Payment within 15 minutes."
        }, links);
    }

    private async Task<ToolRunResult> StageCancelMyBookingAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!caller.IsAuthenticated || string.IsNullOrWhiteSpace(caller.UserId))
        {
            return ToolRunResult.Fail("Please sign in to cancel your booking.");
        }

        var key = ChatToolArgs.GetString(args, "bookingIdOrConfirmation");
        var booking = await ChatToolArgs.ResolveBookingAsync(_db, key, includeFolioAndRoom: true, ct);
        if (booking is null || booking.UserId != caller.UserId)
        {
            return ToolRunResult.Fail("Booking not found under your account.");
        }

        if (booking.Status == BookingStatus.Completed)
            return ToolRunResult.Fail("Completed stays cannot be cancelled.");
        if (booking.Status == BookingStatus.CheckedIn)
            return ToolRunResult.Fail("Checked-in stays cannot be self-cancelled online. Please contact Front Desk.");
        if (booking.Status == BookingStatus.Cancelled)
            return ToolRunResult.Fail("This reservation is already cancelled.");

        var policy = ChatToolArgs.ComputeCancellation(booking);
        var conf = ChatToolArgs.ConfirmationCode(booking.Id);

        return ToolRunResult.Stage(new StagedActionDraft
        {
            ActionTitle = $"Cancel Reservation {conf}",
            ImpactSummary = $"Cancels Room #{booking.Room?.RoomNumber ?? 0} ({booking.CheckInDate:dd MMM} – {booking.CheckOutDate:dd MMM}). {policy.PolicyNote}",
            IsDestructive = true,
            Details =
            [
                new() { Label = "Confirmation", Value = conf },
                new() { Label = "Room", Value = $"#{booking.Room?.RoomNumber ?? 0} · {booking.Room?.Name ?? "Room"}" },
                new() { Label = "Refund Eligible", Value = $"{policy.RefundPercentage:0}% (৳{policy.RefundAmount:N0} BDT)" },
                new() { Label = "Retained Fee", Value = $"৳{policy.CancellationFee:N0} BDT" }
            ]
        });
    }

    private async Task<ToolRunResult> ExecuteCancelMyBookingAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!caller.IsAuthenticated || string.IsNullOrWhiteSpace(caller.UserId))
        {
            return ToolRunResult.Fail("Please sign in.");
        }

        var booking = await ChatToolArgs.ResolveBookingAsync(_db, ChatToolArgs.GetString(args, "bookingIdOrConfirmation"), includeFolioAndRoom: true, ct);
        if (booking is null || booking.UserId != caller.UserId)
        {
            return ToolRunResult.Fail("Booking not found under your account.");
        }
        if (booking.Status is BookingStatus.Completed or BookingStatus.CheckedIn or BookingStatus.Cancelled)
        {
            return ToolRunResult.Fail($"Booking cannot be self-cancelled while in '{booking.Status}' status.");
        }

        var policy = ChatToolArgs.ComputeCancellation(booking);
        var oldStatus = booking.Status.ToString();
        booking.Status = BookingStatus.Cancelled;
        booking.UpdatedAt = DateTime.UtcNow;

        if (policy.IsPaid && policy.RefundAmount > 0m)
        {
            var refNum = "REF-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
            _db.FolioPayments.Add(new FolioPayment
            {
                BookingId = booking.Id,
                TransactionType = "Refund",
                PaymentMethod = booking.PaymentMethod ?? "SSLCommerz",
                Amount = policy.RefundAmount,
                ReferenceNumber = refNum,
                Notes = policy.PolicyNote,
                ProcessedByUserId = caller.UserId,
                PaidAt = DateTime.UtcNow
            });

            _db.FinanceTransactions.Add(new FinanceTransaction
            {
                Type = "Expense",
                Category = "Refund",
                Title = $"Cancellation Refund: Room #{booking.Room?.RoomNumber ?? 0} ({booking.GuestName})",
                Description = policy.PolicyNote,
                Amount = policy.RefundAmount,
                PaymentMethod = booking.PaymentMethod ?? "SSLCommerz",
                ReferenceType = "Booking",
                ReferenceId = booking.Id.ToString(),
                RecordedByUserId = caller.UserId,
                TransactionDate = DateTime.UtcNow
            });
        }

        await _db.SaveChangesAsync(ct);
        await _loyalty.RefundPointsForBookingAsync(booking, "Booking cancelled via AI Concierge", caller.UserId, ct);

        var conf = ChatToolArgs.ConfirmationCode(booking.Id);
        await _notifications.DispatchToStaffAsync(
            new NotificationDispatchRequest(
                Title: $"Booking Cancelled: {conf}",
                Message: $"{booking.GuestName} cancelled Room #{booking.Room?.RoomNumber ?? 0} via AI Concierge ({policy.RefundPercentage:0}% refund).",
                Type: "booking",
                Link: "/pms/reservations"
            ),
            targetRole: Roles.FrontDeskManager,
            saveToDatabase: true,
            cancellationToken: ct);

        await _audit.LogAsync(
            action: "ChatbotCancelBooking",
            category: "Reservations",
            entityName: "Booking",
            entityId: booking.Id.ToString(),
            details: $"Guest cancelled {conf} via AI Concierge ({policy.RefundPercentage}% / ৳{policy.RefundAmount:N0})",
            oldValues: new { Status = oldStatus },
            newValues: new { Status = "Cancelled", policy.RefundAmount }
        );

        return ToolRunResult.Success(new
        {
            confirmationNumber = conf,
            policy.RefundPercentage,
            policy.RefundAmount,
            policy.PolicyNote,
            message = $"Reservation {conf} cancelled successfully."
        }, [new ChatLinkSuggestion { Label = "My Bookings", Href = "/bookings" }]);
    }

    private async Task<(Booking? Booking, List<(FoodItem Food, int Qty)> Items, string? Error)> ResolveActiveGuestDiningAsync(
        JsonElement args,
        ChatCallerIdentity caller,
        CancellationToken ct)
    {
        if (!caller.IsAuthenticated || string.IsNullOrWhiteSpace(caller.UserId))
        {
            return (null, [], "Please sign in to place an in-room dining order.");
        }

        var today = ChatToolArgs.TodayBd();
        var activeBooking = await _db.Bookings
            .Include(b => b.Room)
            .Where(b => b.UserId == caller.UserId &&
                        b.Status == BookingStatus.CheckedIn &&
                        b.CheckInDate <= today && b.CheckOutDate >= today)
            .OrderByDescending(b => b.CheckInDate)
            .FirstOrDefaultAsync(ct);

        if (activeBooking is null)
        {
            return (null, [], "In-room dining is only available when you have an active Checked-In stay for today.");
        }

        if (args.ValueKind != JsonValueKind.Object ||
            !args.TryGetProperty("items", out var itemsEl) ||
            itemsEl.ValueKind != JsonValueKind.Array ||
            itemsEl.GetArrayLength() == 0)
        {
            return (null, [], "Please specify at least one dish and quantity.");
        }

        var allFoods = await _db.FoodItems.AsNoTracking().ToListAsync(ct);
        var resolved = new List<(FoodItem Food, int Qty)>();

        foreach (var line in itemsEl.EnumerateArray())
        {
            var key = ChatToolArgs.GetString(line, "foodNameOrId");
            var qty = Math.Clamp(ChatToolArgs.GetInt(line, "quantity") ?? 1, 1, 20);
            if (string.IsNullOrWhiteSpace(key)) continue;

            var food = Guid.TryParse(key, out var fid)
                ? allFoods.FirstOrDefault(f => f.Id == fid)
                : allFoods.FirstOrDefault(f => f.Name.Equals(key, StringComparison.OrdinalIgnoreCase)) ??
                  allFoods.FirstOrDefault(f => f.Name.Contains(key, StringComparison.OrdinalIgnoreCase));

            if (food is null)
            {
                return (null, [], $"Menu dish '{key}' was not found. Please check the menu.");
            }
            if (!food.IsAvailable)
            {
                return (null, [], $"'{food.Name}' is currently sold out.");
            }

            resolved.Add((food, qty));
        }

        if (resolved.Count == 0)
        {
            return (null, [], "No valid dishes specified.");
        }

        return (activeBooking, resolved, null);
    }

    private async Task<ToolRunResult> StageInRoomDiningAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        var (booking, items, err) = await ResolveActiveGuestDiningAsync(args, caller, ct);
        if (err is not null || booking is null) return ToolRunResult.Fail(err ?? "Unable to prepare order.");

        var method = ChatToolArgs.GetString(args, "paymentMethod") == "PayInRoom" ? "Pay Upon Delivery" : "Charge to Room Folio";
        var total = items.Sum(i => i.Food.Price * i.Qty);
        var summary = string.Join(", ", items.Select(i => $"{i.Qty}x {i.Food.Name}"));
        var roomNum = booking.Room?.RoomNumber ?? 0;

        return ToolRunResult.Stage(new StagedActionDraft
        {
            ActionTitle = $"Place In-Room Dining Order (Room #{roomNum})",
            ImpactSummary = $"Sends order ({summary}) to Hotel Velora Kitchen for Room #{roomNum}, totaling ৳{total:N0} ({method}).",
            IsDestructive = false,
            Details =
            [
                new() { Label = "Delivery Room", Value = $"Room #{roomNum}" },
                new() { Label = "Items", Value = summary },
                new() { Label = "Payment", Value = method },
                new() { Label = "Total Amount", Value = $"৳{total:N0} BDT" }
            ]
        });
    }

    private async Task<ToolRunResult> ExecuteInRoomDiningAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        var (booking, items, err) = await ResolveActiveGuestDiningAsync(args, caller, ct);
        if (err is not null || booking is null) return ToolRunResult.Fail(err ?? "Unable to place order.");

        var payChoice = ChatToolArgs.GetString(args, "paymentMethod");
        var paymentMethod = payChoice == "PayInRoom" ? "Cash" : "RoomCharge";
        var paymentStatus = payChoice == "PayInRoom" ? "PendingPayment" : "RoomCharge";
        var notes = ChatToolArgs.GetString(args, "notes");

        var total = items.Sum(i => i.Food.Price * i.Qty);
        var summary = string.Join(", ", items.Select(i => $"{i.Qty}x {i.Food.Name}"));
        if (!string.IsNullOrWhiteSpace(notes)) summary += $" [Notes: {notes}]";

        var roomNum = booking.Room?.RoomNumber ?? 101;
        var order = new RoomServiceOrder
        {
            OrderNumber = $"ORD-{Random.Shared.Next(1000, 9999)}",
            BookingId = booking.Id,
            Destination = $"Room {roomNum}",
            ItemsSummary = summary.Length > 500 ? summary[..497] + "..." : summary,
            TotalAmount = total,
            Status = "Pending",
            PaymentStatus = paymentStatus,
            PaymentMethod = paymentMethod,
            OrderCategory = "InRoomDining",
            OrderTime = DateTime.UtcNow
        };

        _db.RoomServiceOrders.Add(order);
        await _db.SaveChangesAsync(ct);

        await _notifications.DispatchToStaffAsync(
            new NotificationDispatchRequest(
                Title: $"New In-Room Order #{order.OrderNumber}",
                Message: $"Room #{roomNum}: {order.ItemsSummary} (৳{total:N0}).",
                Type: "restaurant",
                Link: "/pms/room-service/orders"
            ),
            targetRole: Roles.RestaurantManager,
            saveToDatabase: true,
            cancellationToken: ct);

        await _audit.LogAsync(
            action: "ChatbotPlaceFoodOrder",
            category: "RoomService",
            entityName: "RoomServiceOrder",
            entityId: order.Id.ToString(),
            details: $"Guest placed order #{order.OrderNumber} via AI Concierge ({total} BDT)"
        );

        return ToolRunResult.Success(new
        {
            order.OrderNumber,
            order.Destination,
            order.ItemsSummary,
            TotalBdt = order.TotalAmount,
            order.PaymentStatus,
            message = $"Order #{order.OrderNumber} sent to the kitchen for {order.Destination}!"
        }, [new ChatLinkSuggestion { Label = "Track In-Room Dining", Href = "/dining/in-room" }]);
    }

    private async Task<ToolRunResult> StageGuestServiceRequestAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!caller.IsAuthenticated || string.IsNullOrWhiteSpace(caller.UserId))
            return ToolRunResult.Fail("Please sign in to submit a room service request.");

        var today = ChatToolArgs.TodayBd();
        var booking = await _db.Bookings
            .AsNoTracking()
            .Include(b => b.Room)
            .Where(b => b.UserId == caller.UserId &&
                        b.Status == BookingStatus.CheckedIn &&
                        b.CheckInDate <= today && b.CheckOutDate >= today)
            .FirstOrDefaultAsync(ct);

        if (booking?.Room is null)
            return ToolRunResult.Fail("Room service & housekeeping requests are available only during an active Checked-In stay.");

        var type = ChatToolArgs.GetString(args, "requestType") ?? "Housekeeping";
        var title = ChatToolArgs.GetString(args, "title");
        var urgency = ChatToolArgs.GetString(args, "urgency") ?? "Normal";
        if (string.IsNullOrWhiteSpace(title)) return ToolRunResult.Fail("Request title is required.");

        return ToolRunResult.Stage(new StagedActionDraft
        {
            ActionTitle = $"Submit {type} Request (Room #{booking.Room.RoomNumber})",
            ImpactSummary = $"Creates a {urgency} {type} ticket for Room #{booking.Room.RoomNumber} and alerts Hotel Services.",
            IsDestructive = false,
            Details =
            [
                new() { Label = "Room", Value = $"Room #{booking.Room.RoomNumber}" },
                new() { Label = "Team", Value = type },
                new() { Label = "Request", Value = title },
                new() { Label = "Urgency", Value = urgency }
            ]
        });
    }

    private async Task<ToolRunResult> ExecuteGuestServiceRequestAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!caller.IsAuthenticated || string.IsNullOrWhiteSpace(caller.UserId))
            return ToolRunResult.Fail("Please sign in.");

        var today = ChatToolArgs.TodayBd();
        var booking = await _db.Bookings
            .Include(b => b.Room)
            .Where(b => b.UserId == caller.UserId &&
                        b.Status == BookingStatus.CheckedIn &&
                        b.CheckInDate <= today && b.CheckOutDate >= today)
            .FirstOrDefaultAsync(ct);

        if (booking?.Room is null)
            return ToolRunResult.Fail("No active Checked-In stay found.");

        var type = ChatToolArgs.GetString(args, "requestType") ?? "Housekeeping";
        var title = ChatToolArgs.GetString(args, "title") ?? "Guest Request";
        var details = ChatToolArgs.GetString(args, "details");
        var isUrgent = string.Equals(ChatToolArgs.GetString(args, "urgency"), "Urgent", StringComparison.OrdinalIgnoreCase);
        var room = booking.Room;

        if (type.Equals("Maintenance", StringComparison.OrdinalIgnoreCase))
        {
            _db.MaintenanceWorkOrders.Add(new MaintenanceWorkOrder
            {
                RoomId = room.Id,
                Location = $"Room #{room.RoomNumber}",
                Title = title,
                Description = $"[Guest Request from {caller.DisplayName}] {details}".Trim(),
                Severity = isUrgent ? "High" : "Medium",
                Status = "Open",
                AssignedTechnician = "Maintenance Staff",
                ReportedAt = DateTime.UtcNow
            });
        }
        else
        {
            _db.HousekeepingTasks.Add(new HousekeepingTask
            {
                RoomId = room.Id,
                RoomNumber = room.RoomNumber,
                RoomCategory = room.Category ?? "Standard",
                Priority = isUrgent ? "Urgent" : "High",
                Status = "Pending",
                AssignedAttendant = "Housekeeping Staff",
                Notes = $"[Guest Request from {caller.DisplayName}: {title}] {details}".Trim(),
                DueTime = BdTimeHelper.FormatFutureBdTime(TimeSpan.FromMinutes(isUrgent ? 30 : 60)),
                CreatedAt = DateTime.UtcNow
            });
        }

        _db.Notifications.Add(new Notification
        {
            Title = $"Guest {type} Request: Room #{room.RoomNumber}",
            Message = $"{caller.DisplayName} requested: {title}",
            Type = type.Equals("Maintenance", StringComparison.OrdinalIgnoreCase) ? "maintenance" : "housekeeping",
            Link = type.Equals("Maintenance", StringComparison.OrdinalIgnoreCase) ? "/pms/maintenance/work-orders" : "/pms/housekeeping/guest-requests",
            TargetRole = Roles.HotelServiceManager,
            CreatedAt = DateTime.UtcNow
        });

        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync("ChatbotGuestServiceRequest", "RoomService", "Booking", booking.Id.ToString(),
            $"Guest requested {type} '{title}' for Room #{room.RoomNumber}");

        return ToolRunResult.Success(new
        {
            roomNumber = room.RoomNumber,
            requestType = type,
            title,
            message = $"Your {type} request for Room #{room.RoomNumber} has been sent to our team."
        }, [new ChatLinkSuggestion { Label = "My Profile & Requests", Href = "/profile" }]);
    }

    private async Task<ToolRunResult> StageUpdateTaskStatusAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!caller.IsPmsUser || string.IsNullOrWhiteSpace(caller.UserId) || caller.PmsContext is null)
            return ToolRunResult.Fail("Only PMS employees can update staff tasks.");

        if (!Guid.TryParse(ChatToolArgs.GetString(args, "taskId"), out var taskId))
            return ToolRunResult.Fail("Valid taskId GUID is required.");

        var task = await _db.StaffTasks
            .AsNoTracking()
            .Include(t => t.Department)
            .FirstOrDefaultAsync(t => t.Id == taskId, ct);

        if (task is null) return ToolRunResult.Fail("Task not found.");

        var p = caller.PmsContext;
        var canUpdate = task.AssignedToUserId == p.UserId ||
                        p.IsAdmin ||
                        task.AssignedByUserId == p.UserId ||
                        (p.IsAnyManager && (p.CanAccessDepartmentScope(task.Category) || p.CanAccessDepartmentScope(task.Department?.Name)));

        if (!canUpdate) return ToolRunResult.Fail("You are not authorized to update this task.");

        var nextStatus = ChatToolArgs.GetString(args, "status") ?? "InProgress";
        return ToolRunResult.Stage(new StagedActionDraft
        {
            ActionTitle = $"Update Task Status → {nextStatus}",
            ImpactSummary = $"Changes task '{task.Title}' from {task.Status} to {nextStatus}.",
            IsDestructive = false,
            Details =
            [
                new() { Label = "Task", Value = task.Title },
                new() { Label = "Current Status", Value = task.Status },
                new() { Label = "New Status", Value = nextStatus }
            ]
        });
    }

    private async Task<ToolRunResult> ExecuteUpdateTaskStatusAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!caller.IsPmsUser || caller.PmsContext is null) return ToolRunResult.Fail("Unauthorized.");
        if (!Guid.TryParse(ChatToolArgs.GetString(args, "taskId"), out var taskId)) return ToolRunResult.Fail("Invalid taskId.");

        var task = await _db.StaffTasks
            .Include(t => t.Department)
            .FirstOrDefaultAsync(t => t.Id == taskId, ct);
        if (task is null) return ToolRunResult.Fail("Task not found.");

        var p = caller.PmsContext;
        var canUpdate = task.AssignedToUserId == p.UserId ||
                        p.IsAdmin ||
                        task.AssignedByUserId == p.UserId ||
                        (p.IsAnyManager && (p.CanAccessDepartmentScope(task.Category) || p.CanAccessDepartmentScope(task.Department?.Name)));
        if (!canUpdate) return ToolRunResult.Fail("Forbidden.");

        var allowed = new[] { "Pending", "InProgress", "Done", "Cancelled" };
        var requested = ChatToolArgs.GetString(args, "status") ?? "Done";
        var canonical = allowed.FirstOrDefault(s => s.Equals(requested, StringComparison.OrdinalIgnoreCase));
        if (canonical is null) return ToolRunResult.Fail("Invalid status. Use Pending, InProgress, Done, or Cancelled.");

        task.Status = canonical;
        task.UpdatedAt = DateTime.UtcNow;
        var notes = ChatToolArgs.GetString(args, "completionNotes");
        if (!string.IsNullOrWhiteSpace(notes)) task.CompletionNotes = notes;
        task.CompletedAt = canonical == "Done" ? DateTime.UtcNow : null;

        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync("ChatbotUpdateTaskStatus", task.Category, "StaffTask", task.Id.ToString(),
            $"Updated task '{task.Title}' to {canonical}");

        return ToolRunResult.Success(new
        {
            task.Id,
            task.Title,
            task.Status,
            message = $"Task '{task.Title}' is now {task.Status}."
        }, [new ChatLinkSuggestion { Label = "Open Assigned Tasks", Href = "/pms/tasks/assigned" }]);
    }

    private async Task<ToolRunResult> StageMarkNotificationsReadAsync(ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!caller.IsAuthenticated || string.IsNullOrWhiteSpace(caller.UserId))
            return ToolRunResult.Fail("Please sign in first.");

        var count = await _db.Notifications
            .AsNoTracking()
            .CountAsync(n => !n.IsRead && n.UserId == caller.UserId, ct);

        return ToolRunResult.Stage(new StagedActionDraft
        {
            ActionTitle = "Mark Personal Notifications as Read",
            ImpactSummary = $"Marks {count} unread personal notification(s) as read.",
            IsDestructive = false,
            Details = [new() { Label = "Unread Count", Value = count.ToString() }]
        });
    }

    private async Task<ToolRunResult> ExecuteMarkNotificationsReadAsync(ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!caller.IsAuthenticated || string.IsNullOrWhiteSpace(caller.UserId))
            return ToolRunResult.Fail("Unauthorized.");

        var items = await _db.Notifications
            .Where(n => !n.IsRead && n.UserId == caller.UserId)
            .ToListAsync(ct);

        foreach (var n in items) n.IsRead = true;
        await _db.SaveChangesAsync(ct);

        return ToolRunResult.Success(new
        {
            markedRead = items.Count,
            message = $"Marked {items.Count} notification(s) as read."
        });
    }
}
