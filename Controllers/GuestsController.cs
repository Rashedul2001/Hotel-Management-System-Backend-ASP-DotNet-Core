using Hotel_Management_System_Backend_dotNet.Data;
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
    [Authorize(Policy = "FrontDeskAccess")]
    public class GuestsController(
        ApplicationDbContext dbContext,
        UserManager<ApplicationUser> userManager,
        IAuditService auditService) : ControllerBase
    {
        private readonly ApplicationDbContext _dbContext = dbContext;
        private readonly UserManager<ApplicationUser> _userManager = userManager;
        private readonly IAuditService _auditService = auditService;

        public sealed class UpdateLoyaltyDto
        {
            public string LoyaltyTier { get; set; } = "Guest"; // Guest | Silver | Gold | Platinum | VIP
            public int? LoyaltyPoints { get; set; }
        }

        public sealed class UpdateGuestPreferencesDto
        {
            public string? PreferredRoomType { get; set; }
            public string? PreferredBedType { get; set; }
            public string? PreferredFloor { get; set; }
            public string? SmokingPreference { get; set; }
            public string? AccessibilityNeeds { get; set; }
            public string? About { get; set; }
        }

        [HttpGet]
        public async Task<IActionResult> GetGuests(
            [FromQuery] string? search,
            [FromQuery] string? tier,
            [FromQuery] bool vipOnly = false,
            CancellationToken cancellationToken = default)
        {
            var guestUsers = await _userManager.GetUsersInRoleAsync(Roles.Guest);
            var guestIds = guestUsers.Select(u => u.Id).ToHashSet();

            var profiles = await _dbContext.UserProfiles
                .AsNoTracking()
                .Where(p => guestIds.Contains(p.UserId))
                .ToDictionaryAsync(p => p.UserId, cancellationToken);

            var bookings = await _dbContext.Bookings
                .AsNoTracking()
                .Include(b => b.Room)
                .Where(b => b.Status != BookingStatus.Cancelled)
                .ToListAsync(cancellationToken);

            var bookingsByUser = bookings
                .Where(b => !string.IsNullOrEmpty(b.UserId) && guestIds.Contains(b.UserId))
                .GroupBy(b => b.UserId)
                .ToDictionary(g => g.Key, g => g.ToList());

            var results = guestUsers.Select(u =>
            {
                profiles.TryGetValue(u.Id, out var profile);
                bookingsByUser.TryGetValue(u.Id, out var uBookings);
                uBookings ??= [];

                var loyaltyTier = string.IsNullOrWhiteSpace(profile?.LoyaltyTier) ? "Guest" : profile!.LoyaltyTier;
                var isVip = loyaltyTier.Equals("VIP", StringComparison.OrdinalIgnoreCase) ||
                            loyaltyTier.Equals("Platinum", StringComparison.OrdinalIgnoreCase) ||
                            loyaltyTier.Equals("Gold", StringComparison.OrdinalIgnoreCase);

                var totalStays = uBookings.Count;
                var totalNights = uBookings.Sum(b => Math.Max(1, b.CheckOutDate.DayNumber - b.CheckInDate.DayNumber));
                var totalSpent = uBookings.Sum(b => (decimal)b.TotalPrice);
                var lastStay = uBookings.OrderByDescending(b => b.CheckOutDate).FirstOrDefault()?.CheckOutDate;

                return new
                {
                    id = u.Id,
                    fullName = u.FullName,
                    email = u.Email ?? string.Empty,
                    phone = u.PhoneNumber ?? string.Empty,
                    city = profile?.City ?? string.Empty,
                    country = profile?.Country ?? string.Empty,
                    nationality = profile?.Country ?? string.Empty,
                    loyaltyTier,
                    loyaltyPoints = profile?.LoyaltyPoints ?? 0,
                    isVip,
                    totalStays,
                    totalNights,
                    totalSpent,
                    lastStayDate = lastStay,
                    preferredRoomType = profile?.PreferredRoomType,
                    preferredBedType = profile?.PreferredBedType,
                    smokingPreference = profile?.SmokingPreference,
                    accessibilityNeeds = profile?.AccessibilityNeeds,
                    profilePictureUrl = u.ProfilePictureUrl,
                    createdAt = u.CreatedAt
                };
            }).AsEnumerable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLowerInvariant();
                results = results.Where(g =>
                    g.fullName.ToLowerInvariant().Contains(term) ||
                    g.email.ToLowerInvariant().Contains(term) ||
                    g.phone.ToLowerInvariant().Contains(term) ||
                    g.city.ToLowerInvariant().Contains(term));
            }

            if (!string.IsNullOrWhiteSpace(tier) && !tier.Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                results = results.Where(g => g.loyaltyTier.Equals(tier.Trim(), StringComparison.OrdinalIgnoreCase));
            }

            if (vipOnly)
            {
                results = results.Where(g => g.isVip);
            }

            var list = results
                .OrderByDescending(g => g.isVip)
                .ThenByDescending(g => g.totalSpent)
                .ThenBy(g => g.fullName)
                .ToList();

            return Ok(list);
        }

        [HttpGet("{userId}")]
        public async Task<IActionResult> GetGuestDetails(string userId, CancellationToken cancellationToken)
        {
            var user = await _userManager.FindByIdAsync(userId);
            if (user is null) return NotFound(new { message = "Guest account not found." });

            var profile = await _dbContext.UserProfiles
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.UserId == userId, cancellationToken);

            var bookings = await _dbContext.Bookings
                .AsNoTracking()
                .Include(b => b.Room)
                .Where(b => b.UserId == userId)
                .OrderByDescending(b => b.CheckInDate)
                .Select(b => new
                {
                    b.Id,
                    ConfirmationNumber = "VEL-" + b.Id.ToString().Substring(0, 8).ToUpper(),
                    RoomNumber = b.Room != null ? b.Room.RoomNumber : 0,
                    RoomName = b.Room != null ? b.Room.Name : "Room",
                    RoomCategory = b.Room != null ? b.Room.Category : "Standard",
                    b.CheckInDate,
                    b.CheckOutDate,
                    b.TotalPrice,
                    Status = b.Status.ToString(),
                    b.BookingSource,
                    IsPaid = b.PaidAt.HasValue,
                    b.SpecialRequests,
                    b.CreatedAt
                })
                .ToListAsync(cancellationToken);

            var reviews = Guid.TryParse(userId, out var parsedUserGuid)
                ? await _dbContext.Reviews
                    .AsNoTracking()
                    .Include(r => r.Room)
                    .Where(r => r.UserId == parsedUserGuid)
                    .OrderByDescending(r => r.CreatedAt)
                    .Select(r => new
                    {
                        r.Id,
                        r.Rating,
                        r.Comment,
                        r.CreatedAt,
                        RoomNumber = r.Room != null ? r.Room.RoomNumber : 0,
                        RoomName = r.Room != null ? r.Room.Name : "Room"
                    })
                    .ToListAsync(cancellationToken)
                : [];

            return Ok(new
            {
                id = user.Id,
                fullName = user.FullName,
                email = user.Email,
                phone = user.PhoneNumber,
                profilePictureUrl = user.ProfilePictureUrl,
                createdAt = user.CreatedAt,
                profile,
                bookings,
                reviews
            });
        }

        [HttpPut("{userId}/loyalty")]
        public async Task<IActionResult> UpdateLoyalty(string userId, [FromBody] UpdateLoyaltyDto dto, CancellationToken cancellationToken)
        {
            var user = await _userManager.FindByIdAsync(userId);
            if (user is null) return NotFound(new { message = "Guest account not found." });

            var profile = await _dbContext.UserProfiles.FirstOrDefaultAsync(p => p.UserId == userId, cancellationToken);
            if (profile is null)
            {
                profile = new UserProfile { UserId = userId, PreferredName = user.FullName };
                _dbContext.UserProfiles.Add(profile);
            }

            profile.LoyaltyTier = string.IsNullOrWhiteSpace(dto.LoyaltyTier) ? "Guest" : dto.LoyaltyTier.Trim();
            if (dto.LoyaltyPoints.HasValue)
            {
                profile.LoyaltyPoints = Math.Max(0, dto.LoyaltyPoints.Value);
            }

            await _dbContext.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                action: "UpdateGuestLoyalty",
                category: "Guests",
                entityName: "UserProfile",
                entityId: userId,
                details: $"Updated {user.FullName} loyalty tier to '{profile.LoyaltyTier}' ({profile.LoyaltyPoints} pts)"
            );

            return Ok(new { userId, profile.LoyaltyTier, profile.LoyaltyPoints });
        }

        [HttpPut("{userId}/preferences")]
        public async Task<IActionResult> UpdatePreferences(string userId, [FromBody] UpdateGuestPreferencesDto dto, CancellationToken cancellationToken)
        {
            var user = await _userManager.FindByIdAsync(userId);
            if (user is null) return NotFound(new { message = "Guest account not found." });

            var profile = await _dbContext.UserProfiles.FirstOrDefaultAsync(p => p.UserId == userId, cancellationToken);
            if (profile is null)
            {
                profile = new UserProfile { UserId = userId, PreferredName = user.FullName };
                _dbContext.UserProfiles.Add(profile);
            }

            if (dto.PreferredRoomType is not null) profile.PreferredRoomType = dto.PreferredRoomType.Trim();
            if (dto.PreferredBedType is not null) profile.PreferredBedType = dto.PreferredBedType.Trim();
            if (dto.PreferredFloor is not null) profile.PreferredFloor = dto.PreferredFloor.Trim();
            if (dto.SmokingPreference is not null) profile.SmokingPreference = dto.SmokingPreference.Trim();
            if (dto.AccessibilityNeeds is not null) profile.AccessibilityNeeds = dto.AccessibilityNeeds.Trim();
            if (dto.About is not null) profile.About = dto.About.Trim();

            await _dbContext.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                action: "UpdateGuestPreferences",
                category: "Guests",
                entityName: "UserProfile",
                entityId: userId,
                details: $"Updated stay preferences & notes for {user.FullName}"
            );

            return Ok(profile);
        }

        [HttpGet("feedback")]
        public async Task<IActionResult> GetGuestFeedback([FromQuery] int? minRating, CancellationToken cancellationToken)
        {
            var query = _dbContext.Reviews
                .AsNoTracking()
                .Include(r => r.Room)
                .AsQueryable();

            if (minRating.HasValue)
            {
                query = query.Where(r => r.Rating >= minRating.Value);
            }

            var reviews = await query
                .OrderByDescending(r => r.CreatedAt)
                .Take(100)
                .Select(r => new
                {
                    r.Id,
                    r.UserId,
                    r.UserName,
                    r.UserAvatar,
                    r.BookingId,
                    r.Rating,
                    r.Comment,
                    r.CreatedAt,
                    r.RoomId,
                    RoomNumber = r.Room != null ? r.Room.RoomNumber : 0,
                    RoomName = r.Room != null ? r.Room.Name : "Room",
                    RoomCategory = r.Room != null ? r.Room.Category : "Standard"
                })
                .ToListAsync(cancellationToken);

            var averageRating = reviews.Count > 0 ? Math.Round(reviews.Average(r => r.Rating), 2) : 0.0;

            return Ok(new
            {
                averageRating,
                totalReviews = reviews.Count,
                reviews
            });
        }
    }
}
