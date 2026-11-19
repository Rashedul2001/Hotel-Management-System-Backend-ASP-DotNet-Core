using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.DTOs.Booking;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Entities.Authorization;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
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
        ILogger<BookingsController> logger) : ControllerBase
    {
        private readonly ApplicationDbContext _dbContext = dbContext;
        private readonly UserManager<ApplicationUser> _userManager = userManager;
        private readonly ISSLCommerzService _sslCommerzService = sslCommerzService;
        private readonly ILogger<BookingsController> _logger = logger;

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

            var today = DateOnly.FromDateTime(DateTime.UtcNow);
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

            if (dto.BookingForSomeoneElse)
            {
                var combinedName = $"{dto.GuestFirstName ?? ""} {dto.GuestLastName ?? ""}".Trim();
                if (string.IsNullOrWhiteSpace(combinedName))
                {
                    return BadRequest(new { message = "Guest name is required when booking for someone else." });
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
                guestEmail = dto.GuestEmail.Trim();
                guestPhone = dto.GuestPhone.Trim();
            }
            else
            {
                var combinedName = $"{dto.GuestFirstName ?? ""} {dto.GuestLastName ?? ""}".Trim();
                guestName = !string.IsNullOrWhiteSpace(combinedName)
                    ? combinedName
                    : (!string.IsNullOrWhiteSpace(profile?.PreferredName) ? profile.PreferredName : user.FullName);

                guestEmail = !string.IsNullOrWhiteSpace(dto.GuestEmail)
                    ? dto.GuestEmail.Trim()
                    : (user.Email ?? string.Empty);

                guestPhone = !string.IsNullOrWhiteSpace(dto.GuestPhone)
                    ? dto.GuestPhone.Trim()
                    : (user.PhoneNumber ?? string.Empty);

                if (string.IsNullOrWhiteSpace(guestName))
                {
                    return BadRequest(new { message = "Guest name is required. Please update your profile or enter name." });
                }

                if (string.IsNullOrWhiteSpace(guestEmail))
                {
                    return BadRequest(new { message = "Guest email is required. Please update your profile or enter email." });
                }

                if (string.IsNullOrWhiteSpace(guestPhone))
                {
                    return BadRequest(new { message = "Guest phone number is required. Please enter a valid phone number." });
                }
            }

            var nights = dto.CheckOutDate.DayNumber - dto.CheckInDate.DayNumber;
            var totalPrice = room.Price * nights;

            int? appliedOfferId = null;
            if (dto.OfferId.HasValue)
            {
                var offer = await _dbContext.Offers
                    .FirstOrDefaultAsync(o => o.Id == dto.OfferId.Value && o.IsActive, cancellationToken);

                if (offer is null || (offer.ValidUntil.HasValue && offer.ValidUntil.Value < DateTime.UtcNow))
                {
                    return BadRequest(new { message = "The selected offer has expired or is no longer active." });
                }

                bool applies = (offer.RoomId.HasValue && offer.RoomId.Value == room.Id) ||
                               (!string.IsNullOrWhiteSpace(offer.Category) && string.Equals(offer.Category, room.Category, StringComparison.OrdinalIgnoreCase));

                if (!applies)
                {
                    return BadRequest(new { message = "The selected offer does not apply to this room or category." });
                }

                var pct = offer.DiscountPercentage ?? 0;
                if (pct > 0)
                {
                    var discountAmount = (totalPrice * pct) / 100;
                    totalPrice = Math.Max(0, totalPrice - discountAmount);
                }
                appliedOfferId = offer.Id;
            }

            var booking = new Booking
            {
                Id = Guid.NewGuid(),
                RoomId = room.Id,
                Room = room,
                UserId = user.Id,
                User = user,
                OfferId = appliedOfferId,
                CheckInDate = dto.CheckInDate,
                CheckOutDate = dto.CheckOutDate,
                GuestsCount = Math.Clamp(dto.GuestsCount, 1, room.Capacity),
                TotalPrice = totalPrice,
                Status = BookingStatus.PendingPayment,
                PaymentExpiresAt = DateTime.UtcNow.AddMinutes(15), // 15-minute hold
                IsBookingForSomeoneElse = dto.BookingForSomeoneElse,
                GuestName = guestName,
                GuestEmail = guestEmail,
                GuestPhone = guestPhone,
                SpecialRequests = dto.SpecialRequests?.Trim(),
                ArrivalTime = dto.ArrivalTime?.Trim(),
                PaymentMethod = "SSLCommerz",
                TransactionId = Guid.NewGuid().ToString("N"),
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            _dbContext.Bookings.Add(booking);
            await _dbContext.SaveChangesAsync(cancellationToken);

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
        // GET CURRENT USER'S BOOKINGS
        // =========================================================
        [HttpGet("my-bookings")]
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
                .Where(b => b.UserId == user.Id)
                .OrderByDescending(b => b.CreatedAt)
                .ToListAsync(cancellationToken);

            var response = bookings.Select(MapToBookingResponse).ToList();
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
            var user = await _userManager.GetUserAsync(User);
            if (user is null)
            {
                return Unauthorized();
            }

            var booking = await _dbContext.Bookings
                .AsNoTracking()
                .Include(b => b.Room)
                    .ThenInclude(r => r!.Images)
                .FirstOrDefaultAsync(b => b.Id == id, cancellationToken);

            if (booking is null)
            {
                return NotFound(new { message = "Booking not found." });
            }

            var isAdmin = User.IsInRole(Roles.Admin) || User.IsInRole(Roles.SuperAdmin) || User.IsInRole(Roles.Staff);
            if (!isAdmin && booking.UserId != user.Id)
            {
                return Forbid();
            }

            return Ok(MapToBookingResponse(booking));
        }

        // =========================================================
        // RETRY / RESUME PAYMENT FOR PENDING BOOKING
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
                .FirstOrDefaultAsync(b => b.Id == id && b.UserId == user.Id, cancellationToken);

            if (booking is null)
            {
                return NotFound(new { message = "Booking not found." });
            }

            if (booking.Status == BookingStatus.Confirmed)
            {
                return BadRequest(new { message = "This booking has already been paid and confirmed." });
            }

            if (booking.Status == BookingStatus.Cancelled)
            {
                return BadRequest(new { message = "This booking was cancelled. Please create a new booking." });
            }

            var now = DateTime.UtcNow;

            // Check if room has an overlap conflict with another confirmed booking
            var hasConflict = await _dbContext.Bookings.AnyAsync(b =>
                b.Id != booking.Id &&
                b.RoomId == booking.RoomId &&
                booking.CheckInDate < b.CheckOutDate &&
                booking.CheckOutDate > b.CheckInDate &&
                (
                    b.Status == BookingStatus.Confirmed ||
                    (b.Status == BookingStatus.PendingPayment && b.PaymentExpiresAt > now)
                ), cancellationToken);

            if (hasConflict)
            {
                booking.Status = BookingStatus.Cancelled;
                await _dbContext.SaveChangesAsync(cancellationToken);
                return Conflict(new { message = "The room is no longer available for these dates. Please choose different dates." });
            }

            // Extend hold for 15 minutes from now
            booking.PaymentExpiresAt = DateTime.UtcNow.AddMinutes(15);
            booking.Status = BookingStatus.PendingPayment;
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
        // CANCEL BOOKING
        // =========================================================
        [HttpPost("{id:guid}/cancel")]
        public async Task<IActionResult> CancelBooking(Guid id, CancellationToken cancellationToken)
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

            booking.Status = BookingStatus.Cancelled;
            booking.UpdatedAt = DateTime.UtcNow;
            await _dbContext.SaveChangesAsync(cancellationToken);

            return Ok(new { message = "Booking cancelled successfully." });
        }

        private static BookingResponseDto MapToBookingResponse(Booking b)
        {
            var nights = Math.Max(1, b.CheckOutDate.DayNumber - b.CheckInDate.DayNumber);
            var firstImage = b.Room?.Images.FirstOrDefault()?.ImageUrl;
            var confNumber = $"VEL-{b.Id.ToString()[..8].ToUpperInvariant()}";

            return new BookingResponseDto
            {
                Id = b.Id,
                ConfirmationNumber = confNumber,
                RoomId = b.RoomId,
                RoomName = b.Room?.Name ?? "Room",
                RoomCategory = b.Room?.Category ?? "Standard",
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
                    BookingStatus.Completed => "completed",
                    BookingStatus.Cancelled => "cancelled",
                    _ => b.Status.ToString().ToLowerInvariant()
                },
                PaymentExpiresAt = b.PaymentExpiresAt,
                IsBookingForSomeoneElse = b.IsBookingForSomeoneElse,
                GuestName = b.GuestName,
                GuestEmail = b.GuestEmail,
                GuestPhone = b.GuestPhone,
                SpecialRequests = b.SpecialRequests,
                ArrivalTime = b.ArrivalTime,
                PaymentMethod = b.PaymentMethod,
                TransactionId = b.TransactionId,
                PaidAt = b.PaidAt,
                CreatedAt = b.CreatedAt
            };
        }
    }
}
