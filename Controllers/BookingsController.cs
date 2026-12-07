using Hotel_Management_System_Backend_dotNet.Common.Constants;
using Hotel_Management_System_Backend_dotNet.Common.Time;
using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.DTOs.Booking;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Entities.Authorization;
using Hotel_Management_System_Backend_dotNet.Hubs;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class BookingsController(
        ApplicationDbContext dbContext,
        UserManager<ApplicationUser> userManager,
        ISSLCommerzService sslCommerzService,
        IAuditService auditService,
        IEmailService emailService,
        INotificationDispatcher notificationDispatcher,
        IHotelSettingsService hotelSettingsService,
        IPmsAccessService pmsAccessService,
        ILoyaltyService loyaltyService,
        IConfiguration configuration,
        IHubContext<DashboardHub> hubContext,
        ILogger<BookingsController> logger) : ControllerBase
    {
        private readonly ApplicationDbContext _dbContext = dbContext;
        private readonly UserManager<ApplicationUser> _userManager = userManager;
        private readonly ISSLCommerzService _sslCommerzService = sslCommerzService;
        private readonly IAuditService _auditService = auditService;
        private readonly IEmailService _emailService = emailService;
        private readonly INotificationDispatcher _notificationDispatcher = notificationDispatcher;
        private readonly IHotelSettingsService _hotelSettingsService = hotelSettingsService;
        private readonly IPmsAccessService _pmsAccessService = pmsAccessService;
        private readonly ILoyaltyService _loyaltyService = loyaltyService;
        private readonly IConfiguration _configuration = configuration;
        private readonly IHubContext<DashboardHub> _hubContext = hubContext;
        private readonly ILogger<BookingsController> _logger = logger;

        private async Task<bool> EnsureFrontDeskOpsAccessAsync(bool allowFinance, CancellationToken ct)
        {
            var caller = await _pmsAccessService.GetCallerContextAsync(User, ct);
            if (caller is null) return false;
            if (caller.IsAdmin || caller.IsFrontDeskManager) return true;
            if (allowFinance && caller.IsFinanceManager) return true;
            return caller.IsStaff && caller.CanAccessDepartmentScope(DepartmentScopes.FrontDesk);
        }

        private string GetFrontendBaseUrl()
        {
            return (_configuration["Frontend:BaseUrl"] ?? "http://localhost:3000").TrimEnd('/');
        }

        private static (bool IsPaid, int DaysBeforeCheckIn, decimal RefundPercentage, decimal RefundAmount, decimal CancellationFee, string PolicyNote) CalculateCancellationPolicy(Booking booking)
        {
            var today = DateOnly.FromDateTime(BdTimeHelper.NowBd());
            var daysBeforeCheckIn = booking.CheckInDate.DayNumber - today.DayNumber;
            var isPaid = booking.PaidAt.HasValue || booking.Status == BookingStatus.Confirmed || booking.Status == BookingStatus.CheckedIn;

            decimal refundPercentage;
            decimal refundAmount;
            string policyNote;

            if (!isPaid)
            {
                refundPercentage = 0m;
                refundAmount = 0m;
                policyNote = "Reservation was unpaid. Booking cancelled with zero cancellation fees.";
            }
            else if (daysBeforeCheckIn >= 7)
            {
                refundPercentage = 100m;
                refundAmount = booking.TotalPrice;
                policyNote = "100% full refund approved per Hotel Velora cancellation policy (cancelled 7 or more days prior to check-in).";
            }
            else if (daysBeforeCheckIn >= 3)
            {
                refundPercentage = 50m;
                refundAmount = Math.Round(booking.TotalPrice * 0.50m, 2);
                policyNote = "50% partial refund approved per Hotel Velora cancellation policy (cancelled between 3 and 6 days prior to check-in; 50% retained).";
            }
            else
            {
                refundPercentage = 0m;
                refundAmount = 0m;
                policyNote = "No refund (0%) applicable per Hotel Velora cancellation policy (cancelled less than 3 days prior to check-in; 100% retained).";
            }

            var cancellationFee = isPaid ? booking.TotalPrice - refundAmount : 0m;
            return (isPaid, daysBeforeCheckIn, refundPercentage, refundAmount, cancellationFee, policyNote);
        }

        private async Task NotifyBookingConfirmedAsync(Booking booking, CancellationToken cancellationToken)
        {
            var confNumber = $"VEL-{booking.Id.ToString()[..8].ToUpperInvariant()}";
            var nights = Math.Max(1, booking.CheckOutDate.DayNumber - booking.CheckInDate.DayNumber);
            var emailAllowed = true;
            if (!string.IsNullOrWhiteSpace(booking.UserId))
            {
                (emailAllowed, _) = await _notificationDispatcher.GetChannelPermissionsAsync(
                    booking.UserId,
                    NotificationCategory.BookingUpdates,
                    cancellationToken);
            }

            var hotelSettings = await _hotelSettingsService.GetHotelSettingsAsync(cancellationToken);
            if (emailAllowed &&
                !string.IsNullOrWhiteSpace(booking.GuestEmail) &&
                !string.Equals(booking.GuestEmail, hotelSettings.FrontDeskEmail, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(booking.GuestEmail, "frontdesk@velora.com", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    await _emailService.SendBookingConfirmationAsync(
                        booking.GuestEmail,
                        new BookingEmailPayload(
                            BookingId: booking.Id,
                            ConfirmationNumber: confNumber,
                            GuestName: booking.GuestName,
                            RoomName: booking.Room?.Name ?? "Hotel Velora Suite",
                            RoomCategory: booking.Room?.Category ?? "Luxury",
                            RoomNumber: booking.Room?.RoomNumber,
                            CheckInDate: booking.CheckInDate,
                            CheckOutDate: booking.CheckOutDate,
                            Nights: nights,
                            GuestsCount: booking.GuestsCount,
                            TotalPrice: booking.TotalPrice,
                            PaymentMethod: booking.PaymentMethod ?? "Pay at Hotel",
                            PaymentStatus: booking.PaidAt.HasValue ? "Paid" : "Confirmed",
                            SpecialRequests: booking.SpecialRequests,
                            BookingUrl: $"{GetFrontendBaseUrl()}/bookings/{booking.Id}"
                        ),
                        cancellationToken);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to send booking confirmation email for {BookingId}", booking.Id);
                }
            }

            if (!string.IsNullOrWhiteSpace(booking.UserId))
            {
                await _notificationDispatcher.DispatchToUserAsync(
                    booking.UserId,
                    new NotificationDispatchRequest(
                        Title: $"Reservation Confirmed: {confNumber}",
                        Message: $"Your stay in {booking.Room?.Name ?? "Hotel Velora"} ({booking.CheckInDate:MMM d} – {booking.CheckOutDate:MMM d, yyyy}) is confirmed.",
                        Type: "booking",
                        Link: $"/bookings/{booking.Id}"
                    ),
                    NotificationCategory.BookingUpdates,
                    saveToDatabase: true,
                    cancellationToken: cancellationToken);
            }
        }

        private async Task NotifyBookingCancelledAsync(
            Booking booking,
            bool isPaid,
            decimal refundPercentage,
            decimal refundAmount,
            decimal cancellationFee,
            string policyNote,
            CancellationToken cancellationToken)
        {
            var confNumber = $"VEL-{booking.Id.ToString()[..8].ToUpperInvariant()}";
            var emailAllowed = true;
            if (!string.IsNullOrWhiteSpace(booking.UserId))
            {
                (emailAllowed, _) = await _notificationDispatcher.GetChannelPermissionsAsync(
                    booking.UserId,
                    NotificationCategory.BookingUpdates,
                    cancellationToken);
            }

            var hotelSettings = await _hotelSettingsService.GetHotelSettingsAsync(cancellationToken);
            if (emailAllowed &&
                !string.IsNullOrWhiteSpace(booking.GuestEmail) &&
                !string.Equals(booking.GuestEmail, hotelSettings.FrontDeskEmail, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(booking.GuestEmail, "frontdesk@velora.com", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    await _emailService.SendBookingCancellationAsync(
                        booking.GuestEmail,
                        new BookingCancellationEmailPayload(
                            BookingId: booking.Id,
                            ConfirmationNumber: confNumber,
                            GuestName: booking.GuestName,
                            RoomName: booking.Room?.Name ?? "Hotel Velora Suite",
                            CheckInDate: booking.CheckInDate,
                            CheckOutDate: booking.CheckOutDate,
                            TotalPrice: booking.TotalPrice,
                            IsPaid: isPaid,
                            RefundPercentage: refundPercentage,
                            RefundAmount: refundAmount,
                            CancellationFee: cancellationFee,
                            PolicyNote: policyNote,
                            BookingUrl: $"{GetFrontendBaseUrl()}/bookings/{booking.Id}"
                        ),
                        cancellationToken);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to send booking cancellation email for {BookingId}", booking.Id);
                }
            }

            if (!string.IsNullOrWhiteSpace(booking.UserId))
            {
                var pushTitle = isPaid && refundAmount > 0 ? "Booking Cancelled & Refund Processed" : $"Booking Cancelled: {confNumber}";
                var pushMessage = isPaid && refundAmount > 0
                    ? $"Your booking #{confNumber} for {booking.Room?.Name ?? "Room"} has been cancelled. A {refundPercentage:N0}% refund of ৳{refundAmount:N0} has been approved."
                    : $"Your booking #{confNumber} for {booking.Room?.Name ?? "Room"} has been cancelled. {policyNote}";

                await _notificationDispatcher.DispatchToUserAsync(
                    booking.UserId,
                    new NotificationDispatchRequest(
                        Title: pushTitle,
                        Message: pushMessage,
                        Type: isPaid && refundAmount > 0 ? "payment" : "booking",
                        Link: $"/bookings/{booking.Id}"
                    ),
                    NotificationCategory.BookingUpdates,
                    saveToDatabase: true,
                    cancellationToken: cancellationToken);
            }
        }

        // =========================================================
        // CREATE BOOKING & INITIATE SSLCOMMERZ 15-MINUTE PAYMENT
        // =========================================================
        [HttpPost]
        public async Task<ActionResult<BookingInitiateResponseDto>> CreateBooking(
            [FromBody] CreateBookingRequestDto dto,
            CancellationToken cancellationToken)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user is null)
            {
                return Unauthorized();
            }

            var today = DateOnly.FromDateTime(BdTimeHelper.NowBd());
            if (dto.CheckInDate < today)
            {
                return BadRequest(new { message = "Check-in date cannot be in the past." });
            }

            if (dto.CheckOutDate <= dto.CheckInDate)
            {
                return BadRequest(new { message = "Check-out date must be after check-in date." });
            }

            var room = await _dbContext.Rooms
                .FirstOrDefaultAsync(r => r.Id == dto.RoomId, cancellationToken);

            if (room is null)
            {
                return NotFound(new { message = "Selected room not found." });
            }

            if (string.Equals(room.Status, "Maintenance", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(room.Status, "Blocked", StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest(new { message = "This room is currently out of service or unavailable for booking." });
            }

            var now = DateTime.UtcNow;

            // Check if room is already booked for overlapping dates
            var isRoomBlocked = await _dbContext.Bookings.AnyAsync(b =>
                b.RoomId == dto.RoomId &&
                dto.CheckInDate < b.CheckOutDate &&
                dto.CheckOutDate > b.CheckInDate &&
                (
                    b.Status == BookingStatus.Confirmed ||
                    b.Status == BookingStatus.CheckedIn ||
                    (b.Status == BookingStatus.PendingPayment && b.PaymentExpiresAt > now)
                ), cancellationToken);

            if (isRoomBlocked)
            {
                return Conflict(new { message = "This room is already reserved for the selected dates." });
            }

            // Fetch profile for prefill data if booking for self
            var profile = await _dbContext.UserProfiles
                .FirstOrDefaultAsync(p => p.UserId == user.Id, cancellationToken);

            string guestName;
            string guestEmail;
            string guestPhone;
            string guestNidNumber;

            var combinedName = dto.GuestFullName?.Trim() ?? string.Empty;

            if (dto.BookingForSomeoneElse)
            {
                if (string.IsNullOrWhiteSpace(combinedName))
                {
                    return BadRequest(new { message = "Guest full name is required when booking for someone else." });
                }

                if (string.IsNullOrWhiteSpace(dto.GuestNidNumber))
                {
                    return BadRequest(new { message = "Guest NID number is required when booking for someone else." });
                }

                if (string.IsNullOrWhiteSpace(dto.GuestEmail) || !dto.GuestEmail.Contains('@'))
                {
                    return BadRequest(new { message = "A valid guest email is required when booking for someone else." });
                }

                if (string.IsNullOrWhiteSpace(dto.GuestPhone))
                {
                    return BadRequest(new { message = "A valid guest phone number is required when booking for someone else." });
                }

                guestName = combinedName;
                guestNidNumber = dto.GuestNidNumber.Trim();
                guestEmail = dto.GuestEmail.Trim();
                guestPhone = dto.GuestPhone.Trim();
            }
            else
            {
                guestName = !string.IsNullOrWhiteSpace(combinedName)
                    ? combinedName
                    : (!string.IsNullOrWhiteSpace(profile?.PreferredName) ? profile.PreferredName : user.FullName);

                guestNidNumber = !string.IsNullOrWhiteSpace(dto.GuestNidNumber)
                    ? dto.GuestNidNumber.Trim()
                    : (profile?.NationalId?.Trim() ?? string.Empty);

                guestEmail = !string.IsNullOrWhiteSpace(dto.GuestEmail)
                    ? dto.GuestEmail.Trim()
                    : (user.Email ?? string.Empty);

                guestPhone = !string.IsNullOrWhiteSpace(dto.GuestPhone)
                    ? dto.GuestPhone.Trim()
                    : (user.PhoneNumber ?? string.Empty);

                if (string.IsNullOrWhiteSpace(guestName))
                {
                    return BadRequest(new { message = "Guest full name is required. Please update your profile or enter your full name." });
                }

                if (string.IsNullOrWhiteSpace(guestNidNumber))
                {
                    return BadRequest(new { message = "Guest NID number is required." });
                }

                if (string.IsNullOrWhiteSpace(guestEmail))
                {
                    return BadRequest(new { message = "Guest email is required. Please update your profile or enter email." });
                }

                if (string.IsNullOrWhiteSpace(guestPhone))
                {
                    return BadRequest(new { message = "Guest phone number is required. Please enter a valid phone number." });
                }

                if (profile is not null && string.IsNullOrWhiteSpace(profile.NationalId))
                {
                    profile.NationalId = guestNidNumber;
                    profile.UpdatedAt = DateTime.UtcNow;
                }
            }

            var nights = dto.CheckOutDate.DayNumber - dto.CheckInDate.DayNumber;
            var roomSubtotal = room.Price * nights;

            int? appliedOfferId = null;
            int offerPct = 0;
            if (dto.OfferId.HasValue)
            {
                var offer = await _dbContext.Offers
                    .FirstOrDefaultAsync(o => o.Id == dto.OfferId.Value && o.IsActive, cancellationToken);

                if (offer is null || (offer.ValidUntil.HasValue && offer.ValidUntil.Value < DateTime.UtcNow))
                {
                    return BadRequest(new { message = "The selected offer has expired or is no longer active." });
                }

                bool applies = offer.RoomId.HasValue
                    ? offer.RoomId.Value == room.Id
                    : (string.IsNullOrWhiteSpace(offer.Category) ||
                       string.Equals(offer.Category, room.Category, StringComparison.OrdinalIgnoreCase));

                if (!applies)
                {
                    return BadRequest(new { message = "The selected offer does not apply to this room or category." });
                }

                offerPct = offer.DiscountPercentage ?? 0;
                appliedOfferId = offer.Id;
            }

            var loyaltyQuote = await _loyaltyService.CalculateCheckoutQuoteAsync(
                user.Id,
                roomSubtotal,
                offerPct,
                dto.RedeemPoints ?? 0,
                cancellationToken);

            var finalOfferId = loyaltyQuote.AppliedDiscountSource == "Offer" ? appliedOfferId : null;
            var loyaltySavings = (loyaltyQuote.AppliedDiscountSource == "LoyaltyTier" ? loyaltyQuote.TierDiscountAmount : 0)
                                 + loyaltyQuote.PointsDiscountAmount;

            var booking = new Booking
            {
                Id = Guid.NewGuid(),
                RoomId = room.Id,
                Room = room,
                UserId = user.Id,
                User = user,
                OfferId = finalOfferId,
                CheckInDate = dto.CheckInDate,
                CheckOutDate = dto.CheckOutDate,
                GuestsCount = Math.Clamp(dto.GuestsCount, 1, room.Capacity),
                TotalPrice = loyaltyQuote.FinalPayableTotal,
                LoyaltyDiscountAmount = loyaltySavings,
                PointsRedeemed = loyaltyQuote.PointsRedeemed,
                Status = BookingStatus.PendingPayment,
                PaymentExpiresAt = DateTime.UtcNow.AddMinutes(15), // 15-minute hold
                IsBookingForSomeoneElse = dto.BookingForSomeoneElse,
                GuestName = guestName,
                GuestNidNumber = guestNidNumber,
                GuestEmail = guestEmail,
                GuestPhone = guestPhone,
                SpecialRequests = dto.SpecialRequests?.Trim(),
                ArrivalTime = string.IsNullOrWhiteSpace(dto.ArrivalTime)
                    ? null
                    : BdTimeHelper.NormalizeToBdAmPm(dto.ArrivalTime),
                PaymentMethod = "SSLCommerz",
                TransactionId = Guid.NewGuid().ToString("N"),
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            _dbContext.Bookings.Add(booking);
            await _dbContext.SaveChangesAsync(cancellationToken);

            if (loyaltyQuote.PointsRedeemed > 0)
            {
                await _loyaltyService.RedeemPointsForBookingAsync(booking, loyaltyQuote.PointsRedeemed, user.Id, cancellationToken);
            }

            // Initiate payment with SSLCommerz
            var customerAddress = profile?.Address ?? "Dhaka";
            var customerCity = profile?.City ?? "Dhaka";

            var sslResponse = await _sslCommerzService.InitiatePaymentAsync(
                booking,
                customerAddress,
                customerCity,
                cancellationToken);

            if (!string.Equals(sslResponse.Status, "SUCCESS", StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(sslResponse.GatewayPageURL))
            {
                _logger.LogWarning("SSLCommerz initiation failed for booking {BookingId}: {Reason}", booking.Id, sslResponse.FailedReason);

                return StatusCode(StatusCodes.Status502BadGateway, new
                {
                    message = "Could not initialize SSLCommerz payment gateway. " + (sslResponse.FailedReason ?? "Please try again later."),
                    bookingId = booking.Id
                });
            }

            booking.PaymentSessionKey = sslResponse.SessionKey;
            await _dbContext.SaveChangesAsync(cancellationToken);

            var confirmationNumber = $"VEL-{booking.Id.ToString()[..8].ToUpperInvariant()}";

            await _auditService.LogAsync(
                action: "CreateBooking",
                category: "Reservations",
                entityName: "Booking",
                entityId: booking.Id.ToString(),
                details: $"Guest booking initiated for {booking.GuestName} (Room #{room.RoomNumber}, ৳{booking.TotalPrice:N0})",
                newValues: new { booking.GuestName, booking.RoomId, booking.TotalPrice, booking.CheckInDate, booking.CheckOutDate }
            );

            return Ok(new BookingInitiateResponseDto
            {
                BookingId = booking.Id,
                ConfirmationNumber = confirmationNumber,
                TotalPrice = (int)booking.TotalPrice,
                PaymentExpiresAt = booking.PaymentExpiresAt,
                GatewayPageUrl = sslResponse.GatewayPageURL
            });
        }

        // =========================================================
        // GET ALL RESERVATIONS (STAFF / FRONT DESK / PMS)
        // =========================================================
        [HttpGet]
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.FrontDeskManager},{Roles.FinanceManager},{Roles.Staff}")]
        public async Task<ActionResult<List<BookingResponseDto>>> GetReservations(
            [FromQuery] string? search,
            [FromQuery] string? status,
            [FromQuery] string? category,
            [FromQuery] DateOnly? checkInDate,
            [FromQuery] DateOnly? checkOutDate,
            [FromQuery] string? view,
            [FromQuery] int limit = 100,
            CancellationToken cancellationToken = default)
        {
            if (!await EnsureFrontDeskOpsAccessAsync(allowFinance: true, cancellationToken))
            {
                return Forbid();
            }

            var query = _dbContext.Bookings
                .AsNoTracking()
                .Include(b => b.Room)
                    .ThenInclude(r => r!.Images)
                .Include(b => b.FolioCharges)
                .Include(b => b.FolioPayments)
                .AsQueryable();

            var today = DateOnly.FromDateTime(BdTimeHelper.NowBd());

            // 1. View filters
            if (string.Equals(view, "arrivals", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(b => b.CheckInDate == today && b.Status != BookingStatus.Cancelled);
            }
            else if (string.Equals(view, "departures", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(b => b.CheckOutDate == today && b.Status != BookingStatus.Cancelled);
            }
            else if (string.Equals(view, "in-house", StringComparison.OrdinalIgnoreCase) || string.Equals(view, "inhouse", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(b => b.Status == BookingStatus.CheckedIn || (b.Status == BookingStatus.Confirmed && b.CheckInDate <= today && b.CheckOutDate >= today));
            }
            else if (string.Equals(view, "upcoming", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(b => b.CheckInDate > today && b.Status != BookingStatus.Cancelled);
            }

            // 2. Status filter
            if (!string.IsNullOrWhiteSpace(status) && !string.Equals(status, "all", StringComparison.OrdinalIgnoreCase))
            {
                var s = status.Trim().ToLowerInvariant();
                if (s == "confirmed")
                    query = query.Where(b => b.Status == BookingStatus.Confirmed);
                else if (s == "checked-in" || s == "checkedin" || s == "in-house" || s == "inhouse")
                    query = query.Where(b => b.Status == BookingStatus.CheckedIn);
                else if (s == "checked-out" || s == "checkedout" || s == "completed")
                    query = query.Where(b => b.Status == BookingStatus.Completed);
                else if (s == "pending" || s == "pendingpayment")
                    query = query.Where(b => b.Status == BookingStatus.PendingPayment);
                else if (s == "cancelled")
                    query = query.Where(b => b.Status == BookingStatus.Cancelled);
                else if (s == "no-show" || s == "noshow")
                    query = query.Where(b => b.Status == BookingStatus.NoShow);
            }

            // 3. Category filter
            if (!string.IsNullOrWhiteSpace(category) && !string.Equals(category, "all", StringComparison.OrdinalIgnoreCase))
            {
                var cat = category.Trim().ToLower();
                query = query.Where(b => b.Room != null && b.Room.Category.ToLower() == cat);
            }

            // 4. Date filters
            if (checkInDate.HasValue)
            {
                query = query.Where(b => b.CheckInDate >= checkInDate.Value);
            }
            if (checkOutDate.HasValue)
            {
                query = query.Where(b => b.CheckOutDate <= checkOutDate.Value);
            }

            // 5. Search query
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                query = query.Where(b =>
                    b.GuestName.ToLower().Contains(term) ||
                    b.GuestEmail.ToLower().Contains(term) ||
                    b.GuestPhone.ToLower().Contains(term) ||
                    (b.TransactionId != null && b.TransactionId.ToLower().Contains(term)) ||
                    (b.Room != null && b.Room.Name.ToLower().Contains(term)) ||
                    (b.Room != null && b.Room.RoomNumber.ToString().Contains(term)));
            }

            var bookings = await query
                .OrderByDescending(b => b.CreatedAt)
                .Take(limit)
                .ToListAsync(cancellationToken);

            var response = bookings.Select(b => MapToBookingResponse(b)).ToList();
            await AttachLoyaltyMetadataAsync(response, bookings, cancellationToken);
            return Ok(response);
        }

        // =========================================================
        // FRONT DESK SUMMARY (KPI COUNTERS FOR DASHBOARD & QUEUES)
        // =========================================================
        [HttpGet("front-desk-summary")]
        [Authorize(Policy = "FrontDeskOperationsAccess")]
        public async Task<IActionResult> GetFrontDeskSummary(CancellationToken cancellationToken)
        {
            if (!await EnsureFrontDeskOpsAccessAsync(allowFinance: false, cancellationToken))
            {
                return Forbid();
            }

            var today = DateOnly.FromDateTime(BdTimeHelper.NowBd());

            var bookingsToday = await _dbContext.Bookings
                .AsNoTracking()
                .Where(b => b.Status != BookingStatus.Cancelled &&
                            (b.CheckInDate == today || b.CheckOutDate == today || b.Status == BookingStatus.CheckedIn))
                .ToListAsync(cancellationToken);

            var totalArrivals = bookingsToday.Count(b => b.CheckInDate == today);
            var arrivalsCheckedIn = bookingsToday.Count(b => b.CheckInDate == today && b.Status == BookingStatus.CheckedIn);
            var arrivalsPending = totalArrivals - arrivalsCheckedIn;

            var totalDepartures = bookingsToday.Count(b => b.CheckOutDate == today);
            var departuresCheckedOut = bookingsToday.Count(b => b.CheckOutDate == today && b.Status == BookingStatus.Completed);
            var departuresPending = totalDepartures - departuresCheckedOut;

            var inHouseGuests = bookingsToday.Count(b => b.Status == BookingStatus.CheckedIn ||
                (b.Status == BookingStatus.Confirmed && b.CheckInDate <= today && b.CheckOutDate >= today));

            var totalRooms = await _dbContext.Rooms.CountAsync(cancellationToken);
            var occupiedRooms = await _dbContext.Rooms.CountAsync(r => r.Status == Statuses.Occupied, cancellationToken);
            var availableRooms = await _dbContext.Rooms.CountAsync(r => r.Status == Statuses.Available, cancellationToken);
            var cleaningRooms = await _dbContext.Rooms.CountAsync(r => r.Status == Statuses.Cleaning, cancellationToken);

            var occupancyRate = totalRooms > 0 ? (double)occupiedRooms / totalRooms * 100 : 0.0;

            return Ok(new
            {
                today = today.ToString("yyyy-MM-dd"),
                arrivals = new
                {
                    total = totalArrivals,
                    checkedIn = arrivalsCheckedIn,
                    pending = Math.Max(0, arrivalsPending)
                },
                departures = new
                {
                    total = totalDepartures,
                    checkedOut = departuresCheckedOut,
                    pending = Math.Max(0, departuresPending)
                },
                inHouse = inHouseGuests,
                rooms = new
                {
                    total = totalRooms,
                    available = availableRooms,
                    occupied = occupiedRooms,
                    cleaning = cleaningRooms,
                    occupancyRate = Math.Round(occupancyRate, 1)
                }
            });
        }

        // =========================================================
        // CALENDAR TAPE CHART DATA
        // =========================================================
        [HttpGet("calendar")]
        [Authorize(Policy = "FrontDeskOperationsAccess")]
        public async Task<IActionResult> GetCalendarData(
            [FromQuery] int? year,
            [FromQuery] int? month,
            CancellationToken cancellationToken)
        {
            if (!await EnsureFrontDeskOpsAccessAsync(allowFinance: false, cancellationToken))
            {
                return Forbid();
            }

            var now = BdTimeHelper.NowBd();
            var targetYear = year ?? now.Year;
            var targetMonth = month ?? now.Month;

            var startOfMonth = new DateOnly(targetYear, targetMonth, 1);
            var daysInMonth = DateTime.DaysInMonth(targetYear, targetMonth);
            var endOfMonth = new DateOnly(targetYear, targetMonth, daysInMonth);

            var rooms = await _dbContext.Rooms
                .AsNoTracking()
                .OrderBy(r => r.RoomNumber)
                .Select(r => new
                {
                    r.Id,
                    r.RoomNumber,
                    r.Name,
                    r.Category,
                    r.Floor,
                    r.Status,
                    r.Price,
                    r.Capacity,
                    r.BedType
                })
                .ToListAsync(cancellationToken);

            var dbBookings = await _dbContext.Bookings
                .AsNoTracking()
                .Include(b => b.Room)
                .Where(b => b.Status != BookingStatus.Cancelled &&
                            b.CheckInDate <= endOfMonth &&
                            b.CheckOutDate >= startOfMonth)
                .ToListAsync(cancellationToken);

            var bookings = dbBookings.Select(b => new
            {
                b.Id,
                ConfirmationNumber = $"VEL-{b.Id.ToString()[..8].ToUpperInvariant()}",
                b.RoomId,
                RoomNumber = b.Room != null ? b.Room.RoomNumber : 0,
                RoomName = b.Room != null ? b.Room.Name : "",
                RoomCategory = b.Room != null ? b.Room.Category : "",
                b.GuestName,
                b.GuestEmail,
                b.GuestPhone,
                b.CheckInDate,
                b.CheckOutDate,
                b.GuestsCount,
                b.TotalPrice,
                Status = b.Status switch
                {
                    BookingStatus.CheckedIn => "checked-in",
                    BookingStatus.Confirmed => "confirmed",
                    BookingStatus.Completed => "completed",
                    BookingStatus.PendingPayment => "pending",
                    _ => b.Status.ToString().ToLowerInvariant()
                },
                b.PaymentMethod,
                b.SpecialRequests
            }).ToList();

            return Ok(new
            {
                year = targetYear,
                month = targetMonth,
                daysInMonth,
                rooms,
                bookings
            });
        }

        // =========================================================
        // FRONT DESK: CREATE WALK-IN / MANUAL RESERVATION
        // =========================================================
        [HttpPost("staff-create")]
        [Authorize(Policy = "FrontDeskOperationsAccess")]
        public async Task<ActionResult<BookingResponseDto>> StaffCreateBooking(
            [FromBody] StaffCreateBookingRequestDto dto,
            CancellationToken cancellationToken)
        {
            if (!await EnsureFrontDeskOpsAccessAsync(allowFinance: false, cancellationToken))
            {
                return Forbid();
            }

            if (dto.CheckOutDate <= dto.CheckInDate)
            {
                return BadRequest(new { message = "Check-out date must be after check-in date." });
            }

            var room = await _dbContext.Rooms
                .Include(r => r.Images)
                .FirstOrDefaultAsync(r => r.Id == dto.RoomId, cancellationToken);

            if (room is null)
            {
                return NotFound(new { message = "Selected room not found." });
            }

            if (string.Equals(room.Status, Statuses.Maintenance, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(room.Status, Statuses.Blocked, StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest(new { message = $"Room #{room.RoomNumber} is currently '{room.Status}' and unavailable for assignment." });
            }

            var utcNow = DateTime.UtcNow;
            // Check if room has overlapping active bookings or unexpired checkout holds
            var conflict = await _dbContext.Bookings.AnyAsync(b =>
                b.RoomId == dto.RoomId &&
                dto.CheckInDate < b.CheckOutDate &&
                dto.CheckOutDate > b.CheckInDate &&
                (
                    b.Status == BookingStatus.Confirmed ||
                    b.Status == BookingStatus.CheckedIn ||
                    (b.Status == BookingStatus.PendingPayment && b.PaymentExpiresAt > utcNow)
                ),
                cancellationToken);

            if (conflict)
            {
                return Conflict(new { message = $"Room #{room.RoomNumber} is already booked for the selected date range." });
            }

            var nights = Math.Max(1, dto.CheckOutDate.DayNumber - dto.CheckInDate.DayNumber);
            var totalPrice = dto.TotalPrice.HasValue && dto.TotalPrice.Value > 0
                ? dto.TotalPrice.Value
                : room.Price * nights;

            var hotelSettings = await _hotelSettingsService.GetHotelSettingsAsync(cancellationToken);
            var staffUser = await _userManager.GetUserAsync(User);
            var guestName = string.IsNullOrWhiteSpace(dto.GuestName) ? "Walk-in Guest" : dto.GuestName.Trim();
            var guestNidNumber = string.IsNullOrWhiteSpace(dto.GuestNidNumber) ? null : dto.GuestNidNumber.Trim();
            var guestEmail = string.IsNullOrWhiteSpace(dto.GuestEmail) ? string.Empty : dto.GuestEmail.Trim();
            var guestPhone = string.IsNullOrWhiteSpace(dto.GuestPhone) ? hotelSettings.FallbackGuestPhone : dto.GuestPhone.Trim();
            var bookingSource = string.IsNullOrWhiteSpace(dto.BookingSource) ? "WalkIn" : dto.BookingSource.Trim();

            string? assignedGuestUserId = null;
            string? createdTempPassword = null;
            bool hasRealGuestAccount = false;

            var hasRealGuestEmail = !string.IsNullOrWhiteSpace(guestEmail) &&
                                    guestEmail.Contains('@') &&
                                    !guestEmail.Equals(hotelSettings.FrontDeskEmail, StringComparison.OrdinalIgnoreCase) &&
                                    !guestEmail.Equals("frontdesk@velora.com", StringComparison.OrdinalIgnoreCase);

            if (hasRealGuestEmail)
            {
                var existingGuest = await _userManager.FindByEmailAsync(guestEmail);
                if (existingGuest is not null)
                {
                    assignedGuestUserId = existingGuest.Id;
                    hasRealGuestAccount = true;
                }
                else if (dto.CreateGuestAccount)
                {
                    var tempPassword = $"Velora@{Random.Shared.Next(1000, 9999)}aB";
                    var newGuestUser = new ApplicationUser
                    {
                        FullName = guestName,
                        Email = guestEmail,
                        UserName = guestEmail,
                        PhoneNumber = guestPhone,
                        EmailConfirmed = true,
                        CreatedAt = DateTime.UtcNow
                    };

                    var createResult = await _userManager.CreateAsync(newGuestUser, tempPassword);
                    if (createResult.Succeeded)
                    {
                        await _userManager.AddToRoleAsync(newGuestUser, Roles.Guest);
                        _dbContext.UserProfiles.Add(new UserProfile
                        {
                            UserId = newGuestUser.Id,
                            PreferredName = guestName,
                            NationalId = guestNidNumber
                        });
                        assignedGuestUserId = newGuestUser.Id;
                        createdTempPassword = tempPassword;
                        hasRealGuestAccount = true;
                    }
                    else
                    {
                        _logger.LogWarning("Auto guest creation skipped for {Email}: {Errors}",
                            guestEmail,
                            string.Join(", ", createResult.Errors.Select(e => e.Description)));
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(guestEmail))
            {
                guestEmail = hotelSettings.FrontDeskEmail;
            }

            // Never assign walk-in reservation ownership to the staff member if no guest account matched
            if (string.IsNullOrEmpty(assignedGuestUserId))
            {
                assignedGuestUserId = staffUser?.Id;
                if (string.IsNullOrEmpty(assignedGuestUserId))
                {
                    var adminUser = await _userManager.FindByEmailAsync("admin@velora.com") ??
                                    await _dbContext.Users.FirstOrDefaultAsync(cancellationToken);
                    assignedGuestUserId = adminUser?.Id ?? "00000000-0000-0000-0000-000000000000";
                }
            }

            var initialStatus = BookingStatus.Confirmed;
            if (string.Equals(dto.Status, "CheckedIn", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(dto.Status, "checked-in", StringComparison.OrdinalIgnoreCase))
            {
                initialStatus = BookingStatus.CheckedIn;
                room.Status = Statuses.Occupied;
            }

            var isPaidNow = string.Equals(dto.PaymentStatus, "Paid", StringComparison.OrdinalIgnoreCase);
            var paymentMethod = string.IsNullOrWhiteSpace(dto.PaymentMethod)
                ? (isPaidNow ? "Cash" : "Pay at Hotel")
                : dto.PaymentMethod.Trim();

            var booking = new Booking
            {
                Id = Guid.NewGuid(),
                RoomId = room.Id,
                Room = room,
                UserId = assignedGuestUserId,
                BookingSource = bookingSource,
                CreatedByStaffId = staffUser?.Id,
                CheckInDate = dto.CheckInDate,
                CheckOutDate = dto.CheckOutDate,
                GuestsCount = Math.Clamp(dto.GuestsCount, 1, room.Capacity),
                TotalPrice = totalPrice,
                Status = initialStatus,
                IsBookingForSomeoneElse = string.Equals(assignedGuestUserId, staffUser?.Id, StringComparison.Ordinal) && hasRealGuestEmail,
                GuestName = guestName,
                GuestNidNumber = guestNidNumber,
                GuestEmail = guestEmail,
                GuestPhone = guestPhone,
                SpecialRequests = dto.SpecialRequests?.Trim(),
                ArrivalTime = BdTimeHelper.NormalizeToBdAmPm(dto.ArrivalTime, "2:00 PM"),
                PaymentMethod = paymentMethod,
                TransactionId = "FO-" + Guid.NewGuid().ToString("N")[..10].ToUpperInvariant(),
                PaidAt = isPaidNow ? DateTime.UtcNow : null,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            _dbContext.Bookings.Add(booking);

            if (isPaidNow && totalPrice > 0)
            {
                _dbContext.FolioPayments.Add(new FolioPayment
                {
                    BookingId = booking.Id,
                    TransactionType = "Payment",
                    PaymentMethod = paymentMethod,
                    Amount = totalPrice,
                    ReferenceNumber = booking.TransactionId,
                    Notes = $"{bookingSource} payment collected at Front Desk",
                    ProcessedByUserId = staffUser?.Id,
                    PaidAt = booking.PaidAt ?? DateTime.UtcNow
                });

                _dbContext.FinanceTransactions.Add(new FinanceTransaction
                {
                    Type = "Income",
                    Category = "RoomBooking",
                    Title = $"Room #{room.RoomNumber} {bookingSource} Payment — {guestName}",
                    Description = $"Ref: {booking.TransactionId}",
                    Amount = totalPrice,
                    PaymentMethod = paymentMethod,
                    ReferenceType = "Booking",
                    ReferenceId = booking.Id.ToString(),
                    RecordedByUserId = staffUser?.Id,
                    TransactionDate = DateTime.UtcNow
                });
            }

            await _dbContext.SaveChangesAsync(cancellationToken);

            var confNumber = $"VEL-{booking.Id.ToString()[..8].ToUpperInvariant()}";

            if (!string.IsNullOrEmpty(createdTempPassword) && hasRealGuestEmail)
            {
                try
                {
                    await _emailService.SendWalkInWelcomeEmailAsync(
                        guestEmail,
                        guestName,
                        createdTempPassword,
                        confNumber,
                        $"{GetFrontendBaseUrl()}/login",
                        cancellationToken);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed sending walk-in welcome email to {Email}", guestEmail);
                }
            }

            if (hasRealGuestAccount)
            {
                await NotifyBookingConfirmedAsync(booking, cancellationToken);
            }

            await _auditService.LogAsync(
                action: "StaffCreateReservation",
                category: "Reservations",
                entityName: "Booking",
                entityId: booking.Id.ToString(),
                details: $"Staff created reservation for {booking.GuestName} (Room #{room.RoomNumber}, {booking.CheckInDate} to {booking.CheckOutDate}, ৳{booking.TotalPrice:N0})",
                newValues: new { booking.GuestName, booking.RoomId, booking.TotalPrice, booking.Status }
            );

            return CreatedAtAction(nameof(GetBookingById), new { id = booking.Id }, await MapWithLoyaltyAsync(booking, cancellationToken));
        }

        // =========================================================
        // FRONT DESK: CHECK-IN GUEST
        // =========================================================
        [HttpPost("{id:guid}/check-in")]
        [Authorize(Policy = "FrontDeskOperationsAccess")]
        public async Task<ActionResult<BookingResponseDto>> CheckInGuest(Guid id, CancellationToken cancellationToken)
        {
            if (!await EnsureFrontDeskOpsAccessAsync(allowFinance: false, cancellationToken))
            {
                return Forbid();
            }

            var booking = await _dbContext.Bookings
                .Include(b => b.Room)
                    .ThenInclude(r => r!.Images)
                .Include(b => b.FolioCharges)
                .Include(b => b.FolioPayments)
                .FirstOrDefaultAsync(b => b.Id == id, cancellationToken);

            if (booking is null)
            {
                return NotFound(new { message = "Reservation not found." });
            }

            if (booking.Status is BookingStatus.Cancelled or BookingStatus.Completed or BookingStatus.NoShow)
            {
                return BadRequest(new { message = $"Cannot check in a reservation with status '{booking.Status}'." });
            }

            booking.Status = BookingStatus.CheckedIn;
            booking.UpdatedAt = DateTime.UtcNow;

            if (booking.Room != null)
            {
                booking.Room.Status = Statuses.Occupied;
            }

            await _dbContext.SaveChangesAsync(cancellationToken);

            await _notificationDispatcher.DispatchToStaffAsync(
                new NotificationDispatchRequest(
                    Title: $"Check-In Complete: {booking.GuestName}",
                    Message: $"Guest {booking.GuestName} checked in to Room #{booking.Room?.RoomNumber ?? 0}. Room status is now Occupied.",
                    Type: "booking",
                    Link: "/pms/front-desk"
                ),
                targetRole: Roles.FrontDeskManager,
                saveToDatabase: true,
                cancellationToken: cancellationToken);

            if (!string.IsNullOrWhiteSpace(booking.UserId))
            {
                await _notificationDispatcher.DispatchToUserAsync(
                    booking.UserId,
                    new NotificationDispatchRequest(
                        Title: "Welcome! Check-In Complete",
                        Message: $"You are checked in to Room #{booking.Room?.RoomNumber ?? 0} ({booking.Room?.Name ?? "Hotel Velora"}). Enjoy your stay!",
                        Type: "booking",
                        Link: $"/bookings/{booking.Id}"
                    ),
                    NotificationCategory.BookingUpdates,
                    saveToDatabase: true,
                    cancellationToken: cancellationToken);
            }

            await _auditService.LogAsync(
                action: "CheckIn",
                category: "FrontDesk",
                entityName: "Booking",
                entityId: booking.Id.ToString(),
                details: $"Checked in guest {booking.GuestName} to Room #{booking.Room?.RoomNumber ?? 0}",
                oldValues: new { Status = "Confirmed" },
                newValues: new { Status = "CheckedIn", RoomStatus = "Occupied" }
            );

            await _hubContext.Clients.Group(DashboardHub.GroupName).SendAsync(
                "DashboardUpdated",
                new { type = "checkin", bookingId = booking.Id, guestName = booking.GuestName },
                cancellationToken);

            return Ok(await MapWithLoyaltyAsync(booking, cancellationToken));
        }

        // =========================================================
        // FRONT DESK: CHECK-OUT GUEST
        // =========================================================
        [HttpPost("{id:guid}/check-out")]
        [Authorize(Policy = "FrontDeskOperationsAccess")]
        public async Task<ActionResult<BookingResponseDto>> CheckOutGuest(Guid id, CancellationToken cancellationToken)
        {
            if (!await EnsureFrontDeskOpsAccessAsync(allowFinance: false, cancellationToken))
            {
                return Forbid();
            }

            var booking = await _dbContext.Bookings
                .Include(b => b.Room)
                    .ThenInclude(r => r!.Images)
                .Include(b => b.FolioCharges)
                .Include(b => b.FolioPayments)
                .FirstOrDefaultAsync(b => b.Id == id, cancellationToken);

            if (booking is null)
            {
                return NotFound(new { message = "Reservation not found." });
            }

            if (booking.Status is BookingStatus.Cancelled or BookingStatus.Completed or BookingStatus.NoShow)
            {
                return BadRequest(new { message = $"Cannot check in a reservation with status '{booking.Status}'." });
            }

            booking.Status = BookingStatus.Completed;
            booking.CheckedOutAt = DateTime.UtcNow;
            booking.UpdatedAt = DateTime.UtcNow;

            if (booking.Room != null)
            {
                booking.Room.Status = Statuses.Cleaning; // Standard housekeeping queue

                // Automatic checkout turnover cleaning task
                var existingCleaningTask = await _dbContext.HousekeepingTasks
                    .FirstOrDefaultAsync(t => t.RoomId == booking.Room.Id && t.Status != "Clean", cancellationToken);

                if (existingCleaningTask == null)
                {
                    _dbContext.HousekeepingTasks.Add(new HousekeepingTask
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

            await _dbContext.SaveChangesAsync(cancellationToken);

            var staffActorId = _userManager.GetUserId(User);
            await _loyaltyService.AwardStayPointsAsync(booking, staffActorId, cancellationToken);

            await _notificationDispatcher.DispatchToStaffAsync(
                new NotificationDispatchRequest(
                    Title: $"Check-Out Complete: {booking.GuestName}",
                    Message: $"Guest {booking.GuestName} checked out from Room #{booking.Room?.RoomNumber ?? 0}. Room is scheduled for Cleaning.",
                    Type: "housekeeping",
                    Link: "/pms/housekeeping"
                ),
                targetRole: Roles.HotelServiceManager,
                saveToDatabase: true,
                cancellationToken: cancellationToken);

            if (!string.IsNullOrWhiteSpace(booking.UserId))
            {
                await _notificationDispatcher.DispatchToUserAsync(
                    booking.UserId,
                    new NotificationDispatchRequest(
                        Title: "Thank You for Staying With Us!",
                        Message: $"Your check-out from Room #{booking.Room?.RoomNumber ?? 0} is complete. Safe travels from Hotel Velora!",
                        Type: "booking",
                        Link: $"/bookings/{booking.Id}"
                    ),
                    NotificationCategory.BookingUpdates,
                    saveToDatabase: true,
                    cancellationToken: cancellationToken);
            }

            await _auditService.LogAsync(
                action: "CheckOut",
                category: "FrontDesk",
                entityName: "Booking",
                entityId: booking.Id.ToString(),
                details: $"Checked out guest {booking.GuestName} from Room #{booking.Room?.RoomNumber ?? 0}",
                oldValues: new { Status = "CheckedIn" },
                newValues: new { Status = "Completed", RoomStatus = "Cleaning" }
            );

            await _hubContext.Clients.Group(DashboardHub.GroupName).SendAsync(
                "DashboardUpdated",
                new { type = "checkout", bookingId = booking.Id, guestName = booking.GuestName },
                cancellationToken);

            return Ok(await MapWithLoyaltyAsync(booking, cancellationToken));
        }

        // =========================================================
        // FRONT DESK: ROOM TRANSFER / REASSIGN ROOM
        // =========================================================
        [HttpPost("{id:guid}/reassign-room")]
        [Authorize(Policy = "FrontDeskOperationsAccess")]
        public async Task<ActionResult<BookingResponseDto>> ReassignRoom(
            Guid id,
            [FromBody] ReassignRoomRequestDto dto,
            CancellationToken cancellationToken)
        {
            if (!await EnsureFrontDeskOpsAccessAsync(allowFinance: false, cancellationToken))
            {
                return Forbid();
            }

            var booking = await _dbContext.Bookings
                .Include(b => b.Room)
                .Include(b => b.FolioCharges)
                .Include(b => b.FolioPayments)
                .FirstOrDefaultAsync(b => b.Id == id, cancellationToken);

            if (booking is null)
            {
                return NotFound(new { message = "Reservation not found." });
            }

            if (booking.Status is BookingStatus.Cancelled or BookingStatus.Completed or BookingStatus.NoShow)
            {
                return BadRequest(new { message = $"Cannot check in a reservation with status '{booking.Status}'." });
            }

            var newRoom = await _dbContext.Rooms
                .Include(r => r.Images)
                .FirstOrDefaultAsync(r => r.Id == dto.NewRoomId, cancellationToken);

            if (newRoom is null)
            {
                return NotFound(new { message = "Target room not found." });
            }

            // Check conflict on new room
            var conflict = await _dbContext.Bookings.AnyAsync(b =>
                b.Id != booking.Id &&
                b.RoomId == dto.NewRoomId &&
                booking.CheckInDate < b.CheckOutDate &&
                booking.CheckOutDate > b.CheckInDate &&
                (b.Status == BookingStatus.Confirmed || b.Status == BookingStatus.CheckedIn),
                cancellationToken);

            if (conflict)
            {
                return Conflict(new { message = $"Room #{newRoom.RoomNumber} is already occupied or booked for these dates." });
            }

            var oldRoom = booking.Room;
            if (booking.Status == BookingStatus.CheckedIn)
            {
                if (oldRoom != null)
                {
                    oldRoom.Status = Statuses.Cleaning;
                    oldRoom.UpdatedAt = DateTime.UtcNow;
                    if (!await _dbContext.HousekeepingTasks.AnyAsync(t => t.RoomId == oldRoom.Id && t.Status != "Clean", cancellationToken))
                    {
                        _dbContext.HousekeepingTasks.Add(new HousekeepingTask
                        {
                            RoomId = oldRoom.Id,
                            RoomNumber = oldRoom.RoomNumber,
                            RoomCategory = oldRoom.Category,
                            Priority = "High",
                            Status = "Pending",
                            AssignedAttendant = "Housekeeping Staff",
                            Notes = $"Turnover clean after guest room transfer ({booking.GuestName}).",
                            DueTime = BdTimeHelper.FormatFutureBdTime(TimeSpan.FromHours(2)),
                            CreatedAt = DateTime.UtcNow
                        });
                    }
                }
                newRoom.Status = Statuses.Occupied;
                newRoom.UpdatedAt = DateTime.UtcNow;
            }

            booking.RoomId = newRoom.Id;
            booking.Room = newRoom;
            booking.UpdatedAt = DateTime.UtcNow;

            _dbContext.Notifications.Add(new Notification
            {
                Title = $"Room Transfer: {booking.GuestName}",
                Message = $"Guest {booking.GuestName} transferred from Room #{oldRoom?.RoomNumber ?? 0} to Room #{newRoom.RoomNumber}.",
                Type = "booking",
                Link = "/pms/front-desk",
                TargetRole = Roles.FrontDeskManager,
                CreatedAt = DateTime.UtcNow
            });

            await _dbContext.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                action: "RoomTransfer",
                category: "FrontDesk",
                entityName: "Booking",
                entityId: booking.Id.ToString(),
                details: $"Transferred guest {booking.GuestName} from Room #{oldRoom?.RoomNumber ?? 0} to Room #{newRoom.RoomNumber}",
                oldValues: new { RoomId = oldRoom?.Id, RoomNumber = oldRoom?.RoomNumber },
                newValues: new { RoomId = newRoom.Id, RoomNumber = newRoom.RoomNumber }
            );

            return Ok(MapToBookingResponse(booking));
        }

        // =========================================================
        // FRONT DESK: UPDATE STATUS (Confirmed, CheckedIn, Completed, Cancelled, NoShow)
        // =========================================================
        [HttpPatch("{id:guid}/status")]
        [Authorize(Policy = "FrontDeskOperationsAccess")]
        public async Task<ActionResult<BookingResponseDto>> UpdateBookingStatus(
            Guid id,
            [FromBody] UpdateBookingStatusRequestDto dto,
            CancellationToken cancellationToken)
        {
            if (!await EnsureFrontDeskOpsAccessAsync(allowFinance: false, cancellationToken))
            {
                return Forbid();
            }

            var booking = await _dbContext.Bookings
                .Include(b => b.Room)
                    .ThenInclude(r => r!.Images)
                .Include(b => b.FolioCharges)
                .Include(b => b.FolioPayments)
                .FirstOrDefaultAsync(b => b.Id == id, cancellationToken);

            if (booking is null)
            {
                return NotFound(new { message = "Reservation not found." });
            }

            if (booking.Status is BookingStatus.Cancelled or BookingStatus.Completed or BookingStatus.NoShow)
            {
                return BadRequest(new { message = $"Cannot check in a reservation with status '{booking.Status}'." });
            }

            var previousStatus = booking.Status;
            var oldStatus = previousStatus.ToString();
            var s = dto.Status.Trim().ToLowerInvariant();
            if (s == "confirmed")
            {
                booking.Status = BookingStatus.Confirmed;
            }
            else if (s == "checked-in" || s == "checkedin")
            {
                booking.Status = BookingStatus.CheckedIn;
                if (booking.Room != null) booking.Room.Status = Statuses.Occupied;
            }
            else if (s == "completed" || s == "checked-out" || s == "checkedout")
            {
                booking.Status = BookingStatus.Completed;
                booking.CheckedOutAt ??= DateTime.UtcNow;
                if (booking.Room != null)
                {
                    booking.Room.Status = Statuses.Cleaning;
                    booking.Room.UpdatedAt = DateTime.UtcNow;
                    if (!await _dbContext.HousekeepingTasks.AnyAsync(t => t.RoomId == booking.Room.Id && t.Status != "Clean", cancellationToken))
                    {
                        _dbContext.HousekeepingTasks.Add(new HousekeepingTask
                        {
                            RoomId = booking.Room.Id,
                            RoomNumber = booking.Room.RoomNumber,
                            RoomCategory = booking.Room.Category,
                            Priority = "High",
                            Status = "Pending",
                            AssignedAttendant = "Housekeeping Staff",
                            Notes = $"Checkout turnover clean ({booking.GuestName}).",
                            DueTime = BdTimeHelper.FormatFutureBdTime(TimeSpan.FromHours(2)),
                            CreatedAt = DateTime.UtcNow
                        });
                    }
                }
            }
            else if (s == "cancelled")
            {
                booking.Status = BookingStatus.Cancelled;
            }
            else if (s == "no-show" || s == "noshow")
            {
                booking.Status = BookingStatus.NoShow;
            }
            else
            {
                return BadRequest(new { message = $"Unrecognized status '{dto.Status}'." });
            }

            booking.UpdatedAt = DateTime.UtcNow;
            await _dbContext.SaveChangesAsync(cancellationToken);

            var statusActorId = _userManager.GetUserId(User);

            if (previousStatus != BookingStatus.Completed && booking.Status == BookingStatus.Completed)
            {
                await _loyaltyService.AwardStayPointsAsync(booking, statusActorId, cancellationToken);
            }

            if (previousStatus != BookingStatus.Confirmed && booking.Status == BookingStatus.Confirmed)
            {
                await NotifyBookingConfirmedAsync(booking, cancellationToken);
            }
            else if (previousStatus != BookingStatus.Cancelled && booking.Status == BookingStatus.Cancelled)
            {
                await _loyaltyService.RefundPointsForBookingAsync(booking, "Reservation cancelled", statusActorId, cancellationToken);
                var wasPaid = booking.PaidAt.HasValue || previousStatus == BookingStatus.Confirmed || previousStatus == BookingStatus.CheckedIn;
                var policy = CalculateCancellationPolicy(new Booking
                {
                    Id = booking.Id,
                    CheckInDate = booking.CheckInDate,
                    TotalPrice = booking.TotalPrice,
                    PaidAt = wasPaid ? (booking.PaidAt ?? DateTime.UtcNow) : null,
                    Status = previousStatus
                });
                await NotifyBookingCancelledAsync(
                    booking,
                    policy.IsPaid,
                    policy.RefundPercentage,
                    policy.RefundAmount,
                    policy.CancellationFee,
                    policy.PolicyNote,
                    cancellationToken);
            }

            await _auditService.LogAsync(
                action: "UpdateStatus",
                category: "Reservations",
                entityName: "Booking",
                entityId: booking.Id.ToString(),
                details: $"Updated status for {booking.GuestName} from {oldStatus} to {booking.Status}",
                oldValues: new { Status = oldStatus },
                newValues: new { Status = booking.Status.ToString() }
            );

            return Ok(MapToBookingResponse(booking));
        }

        // =========================================================
        // FRONT DESK: UPDATE DETAILS (Guest info, dates, notes)
        // =========================================================
        [HttpPatch("{id:guid}/details")]
        [Authorize(Policy = "FrontDeskOperationsAccess")]
        public async Task<ActionResult<BookingResponseDto>> UpdateBookingDetails(
            Guid id,
            [FromBody] UpdateBookingDetailsRequestDto dto,
            CancellationToken cancellationToken)
        {
            if (!await EnsureFrontDeskOpsAccessAsync(allowFinance: false, cancellationToken))
            {
                return Forbid();
            }

            var booking = await _dbContext.Bookings
                .Include(b => b.Room)
                    .ThenInclude(r => r!.Images)
                .Include(b => b.FolioCharges)
                .Include(b => b.FolioPayments)
                .FirstOrDefaultAsync(b => b.Id == id, cancellationToken);

            if (booking is null)
            {
                return NotFound(new { message = "Reservation not found." });
            }

            if (booking.Status is BookingStatus.Cancelled or BookingStatus.Completed or BookingStatus.NoShow)
            {
                return BadRequest(new { message = $"Cannot check in a reservation with status '{booking.Status}'." });
            }

            if (!string.IsNullOrWhiteSpace(dto.GuestName)) booking.GuestName = dto.GuestName.Trim();
            if (dto.GuestNidNumber != null) booking.GuestNidNumber = string.IsNullOrWhiteSpace(dto.GuestNidNumber) ? null : dto.GuestNidNumber.Trim();
            if (!string.IsNullOrWhiteSpace(dto.GuestEmail)) booking.GuestEmail = dto.GuestEmail.Trim();
            if (!string.IsNullOrWhiteSpace(dto.GuestPhone)) booking.GuestPhone = dto.GuestPhone.Trim();
            if (dto.SpecialRequests != null) booking.SpecialRequests = dto.SpecialRequests.Trim();
            if (dto.ArrivalTime != null) booking.ArrivalTime = BdTimeHelper.NormalizeToBdAmPm(dto.ArrivalTime, booking.ArrivalTime ?? "2:00 PM");
            if (dto.PaymentMethod != null) booking.PaymentMethod = dto.PaymentMethod.Trim();
            if (dto.GuestsCount.HasValue && dto.GuestsCount > 0) booking.GuestsCount = dto.GuestsCount.Value;
            if (dto.TotalPrice.HasValue && dto.TotalPrice > 0) booking.TotalPrice = dto.TotalPrice.Value;

            if (dto.CheckInDate.HasValue && dto.CheckOutDate.HasValue && dto.CheckOutDate > dto.CheckInDate)
            {
                // Verify conflict
                var conflict = await _dbContext.Bookings.AnyAsync(b =>
                    b.Id != booking.Id &&
                    b.RoomId == booking.RoomId &&
                    dto.CheckInDate < b.CheckOutDate &&
                    dto.CheckOutDate > b.CheckInDate &&
                    (b.Status == BookingStatus.Confirmed || b.Status == BookingStatus.CheckedIn),
                    cancellationToken);

                if (conflict)
                {
                    return Conflict(new { message = "Room is occupied or booked by another guest for the updated date range." });
                }

                booking.CheckInDate = dto.CheckInDate.Value;
                booking.CheckOutDate = dto.CheckOutDate.Value;
            }

            booking.UpdatedAt = DateTime.UtcNow;
            await _dbContext.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                action: "UpdateDetails",
                category: "Reservations",
                entityName: "Booking",
                entityId: booking.Id.ToString(),
                details: $"Updated reservation details for {booking.GuestName}",
                newValues: new { booking.GuestName, booking.GuestEmail, booking.GuestPhone, booking.CheckInDate, booking.CheckOutDate, booking.TotalPrice }
            );

            return Ok(MapToBookingResponse(booking));
        }

        // =========================================================
        // FRONT DESK CASHIER: SETTLE FOLIO PAYMENT
        // =========================================================
        [HttpPost("{id:guid}/settle-payment")]
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.FrontDeskManager},{Roles.FinanceManager}")]
        public async Task<ActionResult<BookingResponseDto>> SettlePayment(
            Guid id,
            [FromBody] SettlePaymentRequestDto dto,
            CancellationToken cancellationToken)
        {
            var booking = await _dbContext.Bookings
                .Include(b => b.Room)
                    .ThenInclude(r => r!.Images)
                .Include(b => b.FolioCharges)
                .Include(b => b.FolioPayments)
                .FirstOrDefaultAsync(b => b.Id == id, cancellationToken);

            if (booking is null)
            {
                return NotFound(new { message = "Reservation not found." });
            }

            if (booking.Status is BookingStatus.Cancelled or BookingStatus.Completed or BookingStatus.NoShow)
            {
                return BadRequest(new { message = $"Cannot check in a reservation with status '{booking.Status}'." });
            }

            var staffUser = await _userManager.GetUserAsync(User);
            var method = string.IsNullOrWhiteSpace(dto.PaymentMethod) ? "Cash" : dto.PaymentMethod.Trim();

            var unsettledOrders = await _dbContext.RoomServiceOrders
                .Where(o => o.BookingId == booking.Id && o.PaymentStatus == "RoomCharge" && o.Status != "Cancelled")
                .ToListAsync(cancellationToken);
            var diningRoomCharges = unsettledOrders.Sum(o => o.TotalAmount);

            var roomAndIncidentals = Math.Max(0m, (decimal)booking.TotalPrice - booking.DiscountAmount + booking.TaxAmount + (booking.FolioCharges?.Sum(c => c.Amount) ?? 0m));
            var chargesTotal = roomAndIncidentals + diningRoomCharges;

            // Materialize implicit legacy paid room credit if FolioPayments had 0 rows before settling incidentals/dining
            var isLegacyWebsiteConfirmed = string.Equals(booking.BookingSource, "Website", StringComparison.OrdinalIgnoreCase) &&
                                           booking.Status is BookingStatus.Confirmed or BookingStatus.CheckedIn or BookingStatus.Completed;
            if ((booking.PaidAt.HasValue || isLegacyWebsiteConfirmed) && (booking.FolioPayments is null || booking.FolioPayments.Count == 0))
            {
                var implicitRoomPaid = Math.Max(0m, (decimal)booking.TotalPrice - booking.DiscountAmount + booking.TaxAmount);
                if (implicitRoomPaid > 0m)
                {
                    var implicitRow = new FolioPayment
                    {
                        BookingId = booking.Id,
                        TransactionType = "Payment",
                        PaymentMethod = booking.PaymentMethod ?? "SSLCommerz",
                        Amount = implicitRoomPaid,
                        ReferenceNumber = booking.BankTransactionId ?? booking.TransactionId ?? $"INITIAL-{booking.Id.ToString("N")[..6].ToUpperInvariant()}",
                        Notes = "Recorded initial room payment prior to supplemental folio settlement",
                        ProcessedByUserId = staffUser?.Id,
                        PaidAt = booking.PaidAt ?? booking.CreatedAt
                    };
                    _dbContext.FolioPayments.Add(implicitRow);
                    booking.FolioPayments ??= new List<FolioPayment>();
                    booking.FolioPayments.Add(implicitRow);
                }
            }

            var netPaidBefore = (booking.FolioPayments?.Where(p => !string.Equals(p.TransactionType, "Refund", StringComparison.OrdinalIgnoreCase)).Sum(p => p.Amount) ?? 0m)
                              - (booking.FolioPayments?.Where(p => string.Equals(p.TransactionType, "Refund", StringComparison.OrdinalIgnoreCase)).Sum(p => p.Amount) ?? 0m);
            var remainingBefore = Math.Max(0m, chargesTotal - netPaidBefore);

            var paymentAmount = dto.Amount.HasValue && dto.Amount.Value > 0
                ? (decimal)dto.Amount.Value
                : (remainingBefore > 0m ? remainingBefore : chargesTotal);

            var txnRef = "CASHIER-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
            booking.PaymentMethod = method;
            booking.TransactionId = txnRef;
            booking.UpdatedAt = DateTime.UtcNow;

            if (netPaidBefore + paymentAmount >= chargesTotal)
            {
                booking.PaidAt ??= DateTime.UtcNow;
                foreach (var order in unsettledOrders)
                {
                    order.PaymentStatus = "Paid";
                    order.PaymentMethod = method;
                }
            }

            var folioPayment = new FolioPayment
            {
                BookingId = booking.Id,
                TransactionType = "Payment",
                PaymentMethod = method,
                Amount = paymentAmount,
                ReferenceNumber = txnRef,
                Notes = string.IsNullOrWhiteSpace(dto.Note) ? "Settled via Front Desk Cashier" : dto.Note.Trim(),
                ProcessedByUserId = staffUser?.Id,
                PaidAt = DateTime.UtcNow
            };
            _dbContext.FolioPayments.Add(folioPayment);
            booking.FolioPayments?.Add(folioPayment);

            _dbContext.FinanceTransactions.Add(new FinanceTransaction
            {
                Type = "Income",
                Category = "RoomBooking",
                Title = $"Cashier Payment: Room #{booking.Room?.RoomNumber ?? 0} ({booking.GuestName})",
                Description = $"Folio settlement Ref {txnRef}",
                Amount = paymentAmount,
                PaymentMethod = method,
                ReferenceType = "Booking",
                ReferenceId = booking.Id.ToString(),
                RecordedByUserId = staffUser?.Id,
                TransactionDate = DateTime.UtcNow
            });

            _dbContext.Notifications.Add(new Notification
            {
                Title = $"Cashier Folio Settled: {booking.GuestName}",
                Message = $"Payment of ৳{paymentAmount:N0} settled via {method} for Room #{booking.Room?.RoomNumber ?? 0}.",
                Type = "payment",
                Link = "/pms/front-desk/cashier",
                TargetRole = Roles.FrontDeskManager,
                CreatedAt = DateTime.UtcNow
            });

            await _dbContext.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                action: "PaymentSettled",
                category: "Payments",
                entityName: "Booking",
                entityId: booking.Id.ToString(),
                details: $"Cashier settled payment of ৳{paymentAmount:N0} via {method} for {booking.GuestName} (Room #{booking.Room?.RoomNumber ?? 0})",
                newValues: new { Amount = paymentAmount, Method = method, TransactionId = booking.TransactionId }
            );

            await _hubContext.Clients.Group(DashboardHub.GroupName).SendAsync(
                "DashboardUpdated",
                new { type = "payment", bookingId = booking.Id, amount = paymentAmount },
                cancellationToken);

            return Ok(MapToBookingResponse(booking));
        }

        // =========================================================
        // FRONT DESK CASHIER: TRANSACTIONS & REVENUE SUMMARY
        // =========================================================
        [HttpGet("cashier-transactions")]
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.FrontDeskManager},{Roles.FinanceManager}")]
        public async Task<IActionResult> GetCashierTransactions(CancellationToken cancellationToken)
        {
            var today = BdTimeHelper.NowBd().Date;

            var folioPayments = await _dbContext.FolioPayments
                .AsNoTracking()
                .Include(fp => fp.Booking)
                    .ThenInclude(b => b!.Room)
                .OrderByDescending(fp => fp.PaidAt)
                .Take(100)
                .ToListAsync(cancellationToken);

            var folioBookingIdsWithRows = folioPayments.Select(fp => fp.BookingId).ToHashSet();

            var legacyPaidBookings = await _dbContext.Bookings
                .AsNoTracking()
                .Include(b => b.Room)
                .Where(b => b.PaidAt.HasValue && b.Status != BookingStatus.Cancelled && !folioBookingIdsWithRows.Contains(b.Id))
                .OrderByDescending(b => b.PaidAt)
                .Take(50)
                .ToListAsync(cancellationToken);

            var paidRoomOrders = await _dbContext.RoomServiceOrders
                .AsNoTracking()
                .Include(o => o.Booking)
                .Where(o => (o.PaymentStatus == "Paid" || (o.Status == "Delivered" && (o.PaymentMethod == "Cash" || o.PaymentMethod == "Card"))) && o.Status != "Cancelled")
                .OrderByDescending(o => o.DeliveredAt ?? o.OrderTime)
                .Take(50)
                .ToListAsync(cancellationToken);

            var folioNetSigned = (FolioPayment fp) => string.Equals(fp.TransactionType, "Refund", StringComparison.OrdinalIgnoreCase)
                ? -fp.Amount
                : fp.Amount;

            var todayFolio = folioPayments.Where(fp => fp.PaidAt.Date == today).ToList();
            var todayLegacy = legacyPaidBookings.Where(b => b.PaidAt.HasValue && b.PaidAt.Value.Date == today).ToList();
            var todayPaidOrders = paidRoomOrders.Where(o => (o.DeliveredAt ?? o.OrderTime).Date == today).ToList();

            var folioTodayTotal = todayFolio.Sum(folioNetSigned);
            var folioTodayCash = todayFolio.Where(fp => fp.PaymentMethod.Contains("Cash", StringComparison.OrdinalIgnoreCase)).Sum(folioNetSigned);
            var folioTodayCard = todayFolio.Where(fp => fp.PaymentMethod.Contains("Card", StringComparison.OrdinalIgnoreCase) || fp.PaymentMethod.Contains("SSLCommerz", StringComparison.OrdinalIgnoreCase)).Sum(folioNetSigned);

            var legacyTodayTotal = todayLegacy.Sum(b => (decimal)b.TotalPrice);
            var legacyTodayCash = todayLegacy.Where(b => b.PaymentMethod != null && b.PaymentMethod.Contains("Cash", StringComparison.OrdinalIgnoreCase)).Sum(b => (decimal)b.TotalPrice);
            var legacyTodayCard = todayLegacy.Where(b => b.PaymentMethod != null && (b.PaymentMethod.Contains("Card", StringComparison.OrdinalIgnoreCase) || b.PaymentMethod.Contains("SSLCommerz", StringComparison.OrdinalIgnoreCase))).Sum(b => (decimal)b.TotalPrice);

            var ordersCollectedToday = todayPaidOrders.Sum(o => o.TotalAmount);
            var ordersCashTotal = todayPaidOrders.Where(o => o.PaymentMethod != null && o.PaymentMethod.Contains("Cash", StringComparison.OrdinalIgnoreCase)).Sum(o => o.TotalAmount);
            var ordersCardTotal = todayPaidOrders.Where(o => o.PaymentMethod != null && (o.PaymentMethod.Contains("Card", StringComparison.OrdinalIgnoreCase) || o.PaymentMethod.Contains("SSLCommerz", StringComparison.OrdinalIgnoreCase))).Sum(o => o.TotalAmount);

            var totalCollectedToday = folioTodayTotal + legacyTodayTotal + ordersCollectedToday;
            var cashTotal = folioTodayCash + legacyTodayCash + ordersCashTotal;
            var cardTotal = folioTodayCard + legacyTodayCard + ordersCardTotal;
            var otherTotal = totalCollectedToday - cashTotal - cardTotal;

            var activeBookingsWithFolio = await _dbContext.Bookings
                .AsNoTracking()
                .Include(b => b.Room)
                .Include(b => b.FolioCharges)
                .Include(b => b.FolioPayments)
                .Where(b => b.Status != BookingStatus.Cancelled && b.Status != BookingStatus.NoShow)
                .OrderByDescending(b => b.CreatedAt)
                .Take(100)
                .ToListAsync(cancellationToken);

            var activeIds = activeBookingsWithFolio.Select(b => b.Id).ToList();
            var unsettledByBooking = await _dbContext.RoomServiceOrders
                .AsNoTracking()
                .Where(o => o.BookingId.HasValue && activeIds.Contains(o.BookingId.Value) &&
                            o.PaymentStatus == "RoomCharge" && o.Status != "Cancelled")
                .GroupBy(o => o.BookingId!.Value)
                .ToDictionaryAsync(g => g.Key, g => g.Sum(x => x.TotalAmount), cancellationToken);

            var pendingFolios = activeBookingsWithFolio
                .Select(b =>
                {
                    var dtoItem = MapToBookingResponse(b, unsettledByBooking.GetValueOrDefault(b.Id, 0m));
                    return new
                    {
                        b.Id,
                        ConfirmationNumber = dtoItem.ConfirmationNumber,
                        b.GuestName,
                        b.GuestPhone,
                        b.GuestEmail,
                        RoomNumber = b.Room != null ? b.Room.RoomNumber : 0,
                        RoomCategory = b.Room != null ? b.Room.Category : "",
                        TotalPrice = dtoItem.TotalPrice,
                        AmountPaid = dtoItem.AmountPaid,
                        BalanceDue = dtoItem.BalanceDue,
                        b.CheckInDate,
                        b.CheckOutDate,
                        Status = b.Status.ToString(),
                        b.BookingSource
                    };
                })
                .Where(f => f.BalanceDue > 0m)
                .Take(30)
                .ToList();

            var folioTxns = folioPayments.Select(fp => new
            {
                Id = fp.Id,
                BookingId = fp.BookingId,
                ConfirmationNumber = $"VEL-{fp.BookingId.ToString()[..8].ToUpperInvariant()}",
                TransactionId = fp.ReferenceNumber ?? ("FP-" + fp.Id.ToString()[..8].ToUpperInvariant()),
                GuestName = fp.Booking?.GuestName ?? "Guest",
                GuestPhone = fp.Booking?.GuestPhone ?? "",
                RoomNumber = fp.Booking?.Room?.RoomNumber ?? 0,
                RoomCategory = fp.Booking?.Room?.Category ?? "Room Stay",
                Amount = string.Equals(fp.TransactionType, "Refund", StringComparison.OrdinalIgnoreCase) ? -fp.Amount : fp.Amount,
                TransactionType = fp.TransactionType,
                PaymentMethod = fp.PaymentMethod,
                PaidAt = (DateTime?)fp.PaidAt,
                Status = string.Equals(fp.TransactionType, "Refund", StringComparison.OrdinalIgnoreCase) ? "Refunded" : "Settled"
            }).ToList();

            var legacyTxns = legacyPaidBookings.Select(b => new
            {
                Id = b.Id,
                BookingId = b.Id,
                ConfirmationNumber = $"VEL-{b.Id.ToString()[..8].ToUpperInvariant()}",
                TransactionId = b.TransactionId ?? ("TXN-" + b.Id.ToString()[..8].ToUpperInvariant()),
                GuestName = b.GuestName,
                GuestPhone = b.GuestPhone,
                RoomNumber = b.Room != null ? b.Room.RoomNumber : 0,
                RoomCategory = b.Room != null ? b.Room.Category : "Room Stay",
                Amount = (decimal)b.TotalPrice,
                TransactionType = "Payment",
                PaymentMethod = b.PaymentMethod ?? "Cash",
                PaidAt = b.PaidAt,
                Status = "Settled"
            }).ToList();

            var diningTxns = paidRoomOrders.Select(o => new
            {
                Id = o.Id,
                BookingId = o.BookingId ?? o.Id,
                ConfirmationNumber = o.OrderNumber,
                TransactionId = $"TXN-{o.OrderNumber}",
                GuestName = o.Booking != null ? o.Booking.GuestName : "In-Room Dining Guest",
                GuestPhone = o.Booking != null ? o.Booking.GuestPhone : "",
                RoomNumber = 0,
                RoomCategory = $"Dining / {o.OrderCategory} ({o.Destination})",
                Amount = o.TotalAmount,
                TransactionType = "Payment",
                PaymentMethod = string.IsNullOrWhiteSpace(o.PaymentMethod) ? "Cash" : o.PaymentMethod,
                PaidAt = (DateTime?)(o.DeliveredAt ?? o.OrderTime),
                Status = "Settled"
            }).ToList();

            var transactions = folioTxns
                .Concat(legacyTxns)
                .Concat(diningTxns)
                .OrderByDescending(t => t.PaidAt)
                .Take(100)
                .ToList();

            return Ok(new
            {
                summary = new
                {
                    totalCollectedToday,
                    cashTotal,
                    cardTotal,
                    otherTotal,
                    transactionsCount = todayFolio.Count + todayLegacy.Count + todayPaidOrders.Count
                },
                transactions,
                pendingFolios
            });
        }

        // =========================================================
        // GET CURRENT USER'S BOOKINGS
        // =========================================================
        [HttpGet("my-bookings")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<ActionResult<List<BookingResponseDto>>> GetMyBookings(CancellationToken cancellationToken)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user is null)
            {
                return Unauthorized();
            }

            var bookings = await _dbContext.Bookings
                .AsNoTracking()
                .Include(b => b.Room)
                    .ThenInclude(r => r!.Images)
                .Include(b => b.FolioCharges)
                .Include(b => b.FolioPayments)
                .Where(b => b.UserId == user.Id)
                .OrderByDescending(b => b.CreatedAt)
                .ToListAsync(cancellationToken);

            var response = bookings.Select(b => MapToBookingResponse(b)).ToList();
            await AttachLoyaltyMetadataAsync(response, bookings, cancellationToken);
            return Ok(response);
        }

        // =========================================================
        // GET BOOKING BY ID
        // =========================================================
        [HttpGet("{id:guid}")]
        public async Task<ActionResult<BookingResponseDto>> GetBookingById(
            Guid id,
            CancellationToken cancellationToken)
        {
            var booking = await _dbContext.Bookings
                .AsNoTracking()
                .Include(b => b.Room)
                    .ThenInclude(r => r!.Images)
                .Include(b => b.Room)
                    .ThenInclude(r => r!.Amenities)
                .Include(b => b.FolioCharges)
                .Include(b => b.FolioPayments)
                .FirstOrDefaultAsync(b => b.Id == id, cancellationToken);

            if (booking is null)
            {
                return NotFound(new { message = "Booking not found." });
            }

            var user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return Unauthorized();
            }

            var isAuthorizedStaff = await EnsureFrontDeskOpsAccessAsync(allowFinance: true, cancellationToken);
            if (!isAuthorizedStaff && booking.UserId != user.Id)
            {
                return Forbid();
            }

            return Ok(await MapWithLoyaltyAsync(booking, cancellationToken));
        }

        // =========================================================
        // RETRY / RESUME PAYMENT FOR PENDING OR PAY-LATER BOOKING
        // =========================================================
        [HttpPost("{id:guid}/pay")]
        public async Task<ActionResult<BookingInitiateResponseDto>> ResumePayment(
            Guid id,
            CancellationToken cancellationToken)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user is null)
            {
                return Unauthorized();
            }

            var booking = await _dbContext.Bookings
                .Include(b => b.Room)
                .Include(b => b.FolioCharges)
                .Include(b => b.FolioPayments)
                .FirstOrDefaultAsync(b => b.Id == id && b.UserId == user.Id, cancellationToken);

            if (booking is null)
            {
                return NotFound(new { message = "Booking not found." });
            }

            var mapped = MapToBookingResponse(booking);
            if (string.Equals(mapped.PaymentStatus, "Paid", StringComparison.OrdinalIgnoreCase) && mapped.BalanceDue <= 0m)
            {
                return BadRequest(new { message = "This booking has already been paid in full." });
            }

            if (booking.Status == BookingStatus.Cancelled)
            {
                return BadRequest(new { message = "This booking was cancelled. Please create a new booking." });
            }

            var now = DateTime.UtcNow;

            if (booking.Status == BookingStatus.PendingPayment)
            {
                // Check if room has an overlap conflict with another confirmed booking
                var hasConflict = await _dbContext.Bookings.AnyAsync(b =>
                    b.Id != booking.Id &&
                    b.RoomId == booking.RoomId &&
                    booking.CheckInDate < b.CheckOutDate &&
                    booking.CheckOutDate > b.CheckInDate &&
                    (
                        b.Status == BookingStatus.Confirmed ||
                        b.Status == BookingStatus.CheckedIn ||
                        (b.Status == BookingStatus.PendingPayment && b.PaymentExpiresAt > now)
                    ), cancellationToken);

                if (hasConflict)
                {
                    booking.Status = BookingStatus.Cancelled;
                    await _dbContext.SaveChangesAsync(cancellationToken);
                    await _loyaltyService.RefundPointsForBookingAsync(booking, "Room no longer available", user.Id, cancellationToken);
                    return Conflict(new { message = "The room is no longer available for these dates. Please choose different dates." });
                }

                booking.PaymentExpiresAt = DateTime.UtcNow.AddMinutes(15);
            }

            booking.PaymentMethod = "SSLCommerz";
            if (string.IsNullOrWhiteSpace(booking.TransactionId))
            {
                booking.TransactionId = Guid.NewGuid().ToString("N");
            }
            booking.UpdatedAt = DateTime.UtcNow;
            await _dbContext.SaveChangesAsync(cancellationToken);

            var profile = await _dbContext.UserProfiles
                .FirstOrDefaultAsync(p => p.UserId == user.Id, cancellationToken);

            var customerAddress = profile?.Address ?? "Dhaka";
            var customerCity = profile?.City ?? "Dhaka";

            var sslResponse = await _sslCommerzService.InitiatePaymentAsync(
                booking,
                customerAddress,
                customerCity,
                cancellationToken);

            if (!string.Equals(sslResponse.Status, "SUCCESS", StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(sslResponse.GatewayPageURL))
            {
                return StatusCode(StatusCodes.Status502BadGateway, new
                {
                    message = "Could not initialize SSLCommerz payment gateway. " + (sslResponse.FailedReason ?? "Please try again later.")
                });
            }

            booking.PaymentSessionKey = sslResponse.SessionKey;
            await _dbContext.SaveChangesAsync(cancellationToken);

            var confirmationNumber = $"VEL-{booking.Id.ToString()[..8].ToUpperInvariant()}";

            await _auditService.LogAsync(
                action: "ResumePayment",
                category: "Payments",
                entityName: "Booking",
                entityId: booking.Id.ToString(),
                details: $"Guest resumed payment for {booking.GuestName} (Room #{booking.Room?.RoomNumber ?? 0}, ৳{booking.TotalPrice:N0})",
                newValues: new { booking.GuestName, booking.RoomId, booking.TotalPrice, booking.CheckInDate, booking.CheckOutDate }
            );

            return Ok(new BookingInitiateResponseDto
            {
                BookingId = booking.Id,
                ConfirmationNumber = confirmationNumber,
                TotalPrice = (int)booking.TotalPrice,
                PaymentExpiresAt = booking.PaymentExpiresAt,
                GatewayPageUrl = sslResponse.GatewayPageURL
            });
        }

        // =========================================================
        // CANCELLATION QUOTE & CANCEL BOOKING
        // =========================================================
        [HttpGet("{id:guid}/cancellation-quote")]
        public async Task<IActionResult> GetCancellationQuote(Guid id, CancellationToken cancellationToken)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user is null)
            {
                return Unauthorized();
            }

            var booking = await _dbContext.Bookings
                .FirstOrDefaultAsync(b => b.Id == id, cancellationToken);

            if (booking is null)
            {
                return NotFound(new { message = "Booking not found." });
            }

            var isAdmin = User.IsInRole(Roles.Admin) || User.IsInRole(Roles.SuperAdmin);
            if (!isAdmin && booking.UserId != user.Id)
            {
                return Forbid();
            }

            if (booking.Status == BookingStatus.Completed)
            {
                return BadRequest(new { message = "Completed stays cannot be cancelled." });
            }

            var policy = CalculateCancellationPolicy(booking);

            return Ok(new
            {
                bookingId = booking.Id,
                totalPrice = booking.TotalPrice,
                isPaid = policy.IsPaid,
                daysBeforeCheckIn = policy.DaysBeforeCheckIn,
                refundPercentage = policy.RefundPercentage,
                refundAmount = policy.RefundAmount,
                cancellationFee = policy.CancellationFee,
                policyNote = policy.PolicyNote,
                canCancel = booking.Status != BookingStatus.Cancelled && booking.Status != BookingStatus.Completed
            });
        }

        [HttpPost("{id:guid}/cancel")]
        public async Task<IActionResult> CancelBooking(Guid id, CancellationToken cancellationToken)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user is null)
            {
                return Unauthorized();
            }

            var booking = await _dbContext.Bookings
                .Include(b => b.Room)
                .Include(b => b.FolioCharges)
                .Include(b => b.FolioPayments)
                .FirstOrDefaultAsync(b => b.Id == id, cancellationToken);

            if (booking is null)
            {
                return NotFound(new { message = "Booking not found." });
            }

            var isAdminOrFrontDesk = User.IsInRole(Roles.Admin) || User.IsInRole(Roles.SuperAdmin) || User.IsInRole(Roles.FrontDeskManager);
            if (!isAdminOrFrontDesk && booking.UserId != user.Id)
            {
                return Forbid();
            }

            if (booking.Status == BookingStatus.Completed)
            {
                return BadRequest(new { message = "Completed stays cannot be cancelled." });
            }

            if (booking.Status == BookingStatus.CheckedIn && !isAdminOrFrontDesk)
            {
                return BadRequest(new { message = "Checked-in stays cannot be self-cancelled online. Please contact Front Desk." });
            }

            if (booking.Status == BookingStatus.Cancelled)
            {
                return BadRequest(new { message = "Reservation is already cancelled." });
            }

            var policy = CalculateCancellationPolicy(booking);
            var oldStatus = booking.Status.ToString();
            booking.Status = BookingStatus.Cancelled;
            booking.UpdatedAt = DateTime.UtcNow;

            if (oldStatus == BookingStatus.CheckedIn.ToString() && booking.Room != null)
            {
                booking.Room.Status = Statuses.Cleaning;
                booking.Room.UpdatedAt = DateTime.UtcNow;
            }

            if (policy.IsPaid && policy.RefundAmount > 0m)
            {
                var refNum = "REF-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
                var isLegacyWebsite = string.Equals(booking.BookingSource, "Website", StringComparison.OrdinalIgnoreCase);
                if ((booking.PaidAt.HasValue || isLegacyWebsite) && booking.FolioPayments.Count == 0)
                {
                    _dbContext.FolioPayments.Add(new FolioPayment
                    {
                        BookingId = booking.Id,
                        TransactionType = "Payment",
                        PaymentMethod = booking.PaymentMethod ?? "SSLCommerz",
                        Amount = Math.Max(0m, (decimal)booking.TotalPrice - booking.DiscountAmount + booking.TaxAmount),
                        ReferenceNumber = booking.BankTransactionId ?? booking.TransactionId ?? $"INITIAL-{booking.Id.ToString("N")[..6].ToUpperInvariant()}",
                        Notes = "Recorded initial room payment prior to cancellation refund",
                        ProcessedByUserId = user.Id,
                        PaidAt = booking.PaidAt ?? booking.CreatedAt
                    });
                }

                _dbContext.FolioPayments.Add(new FolioPayment
                {
                    BookingId = booking.Id,
                    TransactionType = "Refund",
                    PaymentMethod = booking.PaymentMethod ?? "SSLCommerz",
                    Amount = policy.RefundAmount,
                    ReferenceNumber = refNum,
                    Notes = policy.PolicyNote,
                    ProcessedByUserId = user.Id,
                    PaidAt = DateTime.UtcNow
                });

                _dbContext.FinanceTransactions.Add(new FinanceTransaction
                {
                    Type = "Expense",
                    Category = "Refund",
                    Title = $"Cancellation Refund: Room #{booking.Room?.RoomNumber ?? 0} ({booking.GuestName})",
                    Description = policy.PolicyNote,
                    Amount = policy.RefundAmount,
                    PaymentMethod = booking.PaymentMethod ?? "SSLCommerz",
                    ReferenceType = "Booking",
                    ReferenceId = booking.Id.ToString(),
                    RecordedByUserId = user.Id,
                    TransactionDate = DateTime.UtcNow
                });
            }

            await _dbContext.SaveChangesAsync(cancellationToken);
            await _loyaltyService.RefundPointsForBookingAsync(booking, "Booking cancelled", user.Id, cancellationToken);

            await NotifyBookingCancelledAsync(
                booking,
                policy.IsPaid,
                policy.RefundPercentage,
                policy.RefundAmount,
                policy.CancellationFee,
                policy.PolicyNote,
                cancellationToken);

            await _auditService.LogAsync(
                action: "CancelBooking",
                category: "Reservations",
                entityName: "Booking",
                entityId: booking.Id.ToString(),
                details: $"Booking cancelled for {booking.GuestName}. Refund: {policy.RefundPercentage}% (৳{policy.RefundAmount:N0}). Policy: {policy.PolicyNote}",
                oldValues: new { Status = oldStatus },
                newValues: new { Status = BookingStatus.Cancelled.ToString(), refundPercentage = policy.RefundPercentage, refundAmount = policy.RefundAmount }
            );

            return Ok(new
            {
                message = "Booking cancelled successfully.",
                refundPercentage = policy.RefundPercentage,
                refundAmount = policy.RefundAmount,
                cancellationFee = policy.CancellationFee,
                daysBeforeCheckIn = policy.DaysBeforeCheckIn,
                policyNote = policy.PolicyNote
            });
        }

        private async Task<BookingResponseDto> MapWithLoyaltyAsync(Booking booking, CancellationToken cancellationToken)
        {
            var diningCharges = await _dbContext.RoomServiceOrders
                .AsNoTracking()
                .Where(o => o.BookingId == booking.Id && o.PaymentStatus == "RoomCharge" && o.Status != "Cancelled")
                .SumAsync(o => (decimal?)o.TotalAmount, cancellationToken) ?? 0m;
            var dto = MapToBookingResponse(booking, diningCharges);
            await AttachLoyaltyMetadataAsync([dto], [booking], cancellationToken);
            return dto;
        }

        private async Task AttachLoyaltyMetadataAsync(
            List<BookingResponseDto> dtos,
            IReadOnlyCollection<Booking> bookings,
            CancellationToken cancellationToken)
        {
            if (dtos.Count == 0 || bookings.Count == 0)
            {
                return;
            }

            var eligibleUserIds = bookings
                .Where(b => !string.IsNullOrWhiteSpace(b.UserId) &&
                            !(b.CreatedByStaffId == b.UserId && !string.Equals(b.BookingSource, "Website", StringComparison.OrdinalIgnoreCase)))
                .Select(b => b.UserId)
                .Distinct()
                .ToList();

            if (eligibleUserIds.Count == 0)
            {
                return;
            }

            var profilesByUser = await _dbContext.UserProfiles
                .AsNoTracking()
                .Where(p => eligibleUserIds.Contains(p.UserId))
                .ToDictionaryAsync(p => p.UserId, cancellationToken);

            var bookingById = bookings.ToDictionary(b => b.Id);

            foreach (var dto in dtos)
            {
                if (!bookingById.TryGetValue(dto.Id, out var booking))
                {
                    continue;
                }

                if (string.IsNullOrWhiteSpace(booking.UserId) ||
                    (booking.CreatedByStaffId == booking.UserId && !string.Equals(booking.BookingSource, "Website", StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                if (profilesByUser.TryGetValue(booking.UserId, out var profile))
                {
                    var tier = _loyaltyService.NormalizeTier(profile.LoyaltyTier);
                    dto.GuestLoyaltyTier = tier;
                    dto.GuestMembershipNumber = profile.MembershipNumber;
                    dto.IsVipGuest = _loyaltyService.IsVipStatus(tier, profile.IsVipOverride);
                    dto.GuestVipNotes = profile.VipNotes;
                }
                else
                {
                    dto.GuestLoyaltyTier = "Guest";
                    dto.IsVipGuest = false;
                }
            }
        }

        private static BookingResponseDto MapToBookingResponse(Booking b) => MapToBookingResponse(b, 0m);

        private static BookingResponseDto MapToBookingResponse(Booking b, decimal unsettledDiningCharges)
        {
            var nights = Math.Max(1, b.CheckOutDate.DayNumber - b.CheckInDate.DayNumber);
            var firstImage = b.Room?.Images?.FirstOrDefault()?.ImageUrl;
            var confNumber = $"VEL-{b.Id.ToString()[..8].ToUpperInvariant()}";

            var extraCharges = b.FolioCharges?.Sum(c => c.Amount) ?? 0m;
            var totalCharges = Math.Max(0m, (decimal)b.TotalPrice - b.DiscountAmount + b.TaxAmount + extraCharges + unsettledDiningCharges);

            var folioPaymentsSum = b.FolioPayments?.Where(p => !string.Equals(p.TransactionType, "Refund", StringComparison.OrdinalIgnoreCase)).Sum(p => p.Amount) ?? 0m;
            var folioRefundsSum = b.FolioPayments?.Where(p => string.Equals(p.TransactionType, "Refund", StringComparison.OrdinalIgnoreCase)).Sum(p => p.Amount) ?? 0m;
            var netPaid = folioPaymentsSum - folioRefundsSum;

            // Legacy reservations created prior to FolioPayment table have PaidAt set with zero FolioPayment rows
            var isLegacyWebsiteConfirmed = string.Equals(b.BookingSource, "Website", StringComparison.OrdinalIgnoreCase) &&
                                           (b.Status == BookingStatus.Confirmed || b.Status == BookingStatus.CheckedIn || b.Status == BookingStatus.Completed);
            if ((b.PaidAt.HasValue || isLegacyWebsiteConfirmed) && (b.FolioPayments is null || b.FolioPayments.Count == 0))
            {
                netPaid = Math.Max(0m, (decimal)b.TotalPrice - b.DiscountAmount + b.TaxAmount);
            }

            var balanceDue = Math.Max(0m, totalCharges - netPaid);
            var isPaid = (balanceDue <= 0m && (b.PaidAt.HasValue || netPaid > 0m || isLegacyWebsiteConfirmed));
            var isRefunded = b.Status == BookingStatus.Cancelled && folioRefundsSum > 0m;

            return new BookingResponseDto
            {
                Id = b.Id,
                ConfirmationNumber = confNumber,
                RoomId = b.RoomId,
                RoomName = b.Room?.Name ?? "Room",
                RoomCategory = b.Room?.Category ?? "Standard",
                RoomNumber = b.Room?.RoomNumber,
                Floor = b.Room?.Floor,
                RoomStatus = b.Room?.Status,
                RoomPrice = b.Room?.Price,
                RoomSize = b.Room?.Size,
                RoomBedCount = b.Room?.BedCount,
                RoomBedType = b.Room?.BedType,
                RoomAmenities = b.Room?.Amenities?.Select(a => a.Name).ToList(),
                RoomImage = firstImage,
                CheckInDate = b.CheckInDate,
                CheckOutDate = b.CheckOutDate,
                Nights = nights,
                GuestsCount = b.GuestsCount,
                TotalPrice = (int)b.TotalPrice,
                Status = b.Status switch
                {
                    BookingStatus.PendingPayment => "pending",
                    BookingStatus.Confirmed => "confirmed",
                    BookingStatus.CheckedIn => "checked-in",
                    BookingStatus.Completed => "completed",
                    BookingStatus.Cancelled => "cancelled",
                    BookingStatus.NoShow => "no-show",
                    _ => b.Status.ToString().ToLowerInvariant()
                },
                PaymentExpiresAt = b.PaymentExpiresAt,
                IsBookingForSomeoneElse = b.IsBookingForSomeoneElse,
                GuestName = b.GuestName,
                GuestNidNumber = b.GuestNidNumber,
                GuestEmail = b.GuestEmail,
                GuestPhone = b.GuestPhone,
                SpecialRequests = b.SpecialRequests,
                ArrivalTime = string.IsNullOrWhiteSpace(b.ArrivalTime)
                    ? null
                    : BdTimeHelper.NormalizeToBdAmPm(b.ArrivalTime, b.ArrivalTime),
                PaymentMethod = b.PaymentMethod ?? "Pay at Hotel",
                PaymentStatus = isRefunded ? "Refunded" : (isPaid ? "Paid" : "Pending"),
                TransactionId = b.TransactionId,
                PaidAt = b.PaidAt,
                BookingSource = b.BookingSource,
                AmountPaid = netPaid,
                BalanceDue = balanceDue,
                LoyaltyDiscountAmount = b.LoyaltyDiscountAmount,
                PointsRedeemed = b.PointsRedeemed,
                PointsEarned = b.PointsEarned,
                CreatedAt = b.CreatedAt,
                UpdatedAt = b.UpdatedAt
            };
        }
    }
}
