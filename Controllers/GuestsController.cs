using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.DTOs.Loyalty;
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
        ILoyaltyService loyaltyService,
        IAuditService auditService) : ControllerBase
    {
        private readonly ApplicationDbContext _dbContext = dbContext;
        private readonly UserManager<ApplicationUser> _userManager = userManager;
        private readonly ILoyaltyService _loyaltyService = loyaltyService;
        private readonly IAuditService _auditService = auditService;

        public sealed class UpdateLoyaltyDto
        {
            public string LoyaltyTier { get; set; } = "Guest"; // Guest | Silver | Gold | Platinum | VIP
            public int? LoyaltyPoints { get; set; }
            public int? PointsDelta { get; set; }
            public bool? IsVipOverride { get; set; }
            public string? VipNotes { get; set; }
            public string? Reason { get; set; }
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

                var loyaltyTier = _loyaltyService.NormalizeTier(profile?.LoyaltyTier);
                var isVipOverride = profile?.IsVipOverride ?? false;
                var isVip = _loyaltyService.IsVipStatus(loyaltyTier, isVipOverride);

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
                    membershipNumber = profile?.MembershipNumber ?? string.Empty,
                    loyaltyTier,
                    loyaltyPoints = profile?.LoyaltyPoints ?? 0,
                    lifetimePoints = profile?.LifetimePoints ?? (profile?.LoyaltyPoints ?? 0),
                    isVip,
                    isVipOverride,
                    vipNotes = profile?.VipNotes,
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
            if (!await _userManager.IsInRoleAsync(user, Roles.Guest))
            {
                return BadRequest(new { message = "Target account is not a guest account." });
            }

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

            var transactions = await _loyaltyService.GetUserTransactionsAsync(userId, 25, cancellationToken);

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
                reviews,
                loyaltyTransactions = transactions
            });
        }

        [HttpPut("{userId}/loyalty")]
        public async Task<IActionResult> UpdateLoyalty(string userId, [FromBody] UpdateLoyaltyDto dto, CancellationToken cancellationToken)
        {
            var targetUser = await _userManager.FindByIdAsync(userId);
            if (targetUser is null) return NotFound(new { message = "Guest account not found." });
            if (!await _userManager.IsInRoleAsync(targetUser, Roles.Guest))
            {
                return BadRequest(new { message = "Loyalty profiles can only be modified for guest accounts." });
            }

            var actorId = _userManager.GetUserId(User) ?? string.Empty;
            var actorIsAdmin = User.IsInRole(Roles.SuperAdmin) || User.IsInRole(Roles.Admin);

            try
            {
                var (profile, transaction) = await _loyaltyService.AdjustGuestLoyaltyAsync(
                    userId,
                    new AdjustGuestLoyaltyRequestDto
                    {
                        LoyaltyTier = dto.LoyaltyTier,
                        PointsDelta = dto.PointsDelta,
                        SetExactPoints = dto.LoyaltyPoints,
                        IsVipOverride = dto.IsVipOverride,
                        VipNotes = dto.VipNotes,
                        Reason = dto.Reason
                    },
                    actorId,
                    actorIsAdmin,
                    cancellationToken);

                return Ok(new
                {
                    userId,
                    profile.MembershipNumber,
                    profile.LoyaltyTier,
                    profile.LoyaltyPoints,
                    profile.LifetimePoints,
                    isVip = _loyaltyService.IsVipStatus(profile.LoyaltyTier, profile.IsVipOverride),
                    profile.IsVipOverride,
                    profile.VipNotes,
                    transaction = transaction is null
                        ? null
                        : new
                        {
                            id = transaction.Id,
                            userId = transaction.UserId,
                            bookingId = transaction.BookingId,
                            transactionType = transaction.TransactionType,
                            pointsDelta = transaction.PointsDelta,
                            balanceAfter = transaction.BalanceAfter,
                            description = transaction.Description,
                            createdAt = transaction.CreatedAt
                        }
                });
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { message = ex.Message });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { message = ex.Message });
            }
        }

        [HttpPost("{userId}/loyalty/adjust")]
        public async Task<IActionResult> AdjustLoyalty(string userId, [FromBody] AdjustGuestLoyaltyRequestDto dto, CancellationToken cancellationToken)
        {
            var targetUser = await _userManager.FindByIdAsync(userId);
            if (targetUser is null) return NotFound(new { message = "Guest account not found." });
            if (!await _userManager.IsInRoleAsync(targetUser, Roles.Guest))
            {
                return BadRequest(new { message = "Loyalty adjustments are only permitted for guest accounts." });
            }

            var actorId = _userManager.GetUserId(User) ?? string.Empty;
            var actorIsAdmin = User.IsInRole(Roles.SuperAdmin) || User.IsInRole(Roles.Admin);

            try
            {
                var (profile, transaction) = await _loyaltyService.AdjustGuestLoyaltyAsync(
                    userId,
                    dto,
                    actorId,
                    actorIsAdmin,
                    cancellationToken);

                return Ok(new
                {
                    userId,
                    profile.MembershipNumber,
                    profile.LoyaltyTier,
                    profile.LoyaltyPoints,
                    profile.LifetimePoints,
                    isVip = _loyaltyService.IsVipStatus(profile.LoyaltyTier, profile.IsVipOverride),
                    profile.IsVipOverride,
                    profile.VipNotes,
                    transaction = transaction is null
                        ? null
                        : new
                        {
                            id = transaction.Id,
                            userId = transaction.UserId,
                            bookingId = transaction.BookingId,
                            transactionType = transaction.TransactionType,
                            pointsDelta = transaction.PointsDelta,
                            balanceAfter = transaction.BalanceAfter,
                            description = transaction.Description,
                            createdAt = transaction.CreatedAt
                        }
                });
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { message = ex.Message });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { message = ex.Message });
            }
        }

        [HttpPut("{userId}/preferences")]
        public async Task<IActionResult> UpdatePreferences(string userId, [FromBody] UpdateGuestPreferencesDto dto, CancellationToken cancellationToken)
        {
            var user = await _userManager.FindByIdAsync(userId);
            if (user is null) return NotFound(new { message = "Guest account not found." });
            if (!await _userManager.IsInRoleAsync(user, Roles.Guest))
            {
                return BadRequest(new { message = "Guest preferences can only be modified for guest accounts." });
            }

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

            return Ok(new
            {
                profile.Id,
                profile.UserId,
                profile.PreferredRoomType,
                profile.PreferredBedType,
                profile.PreferredFloor,
                profile.SmokingPreference,
                profile.AccessibilityNeeds,
                profile.About
            });
        }

        [HttpGet("feedback")]
        public async Task<IActionResult> GetGuestFeedback(
            [FromQuery] int? rating,
            [FromQuery] int? minRating,
            [FromQuery] string? category,
            [FromQuery] string? search,
            CancellationToken cancellationToken)
        {
            var allReviews = await _dbContext.Reviews
                .AsNoTracking()
                .Include(r => r.Room)
                .OrderByDescending(r => r.CreatedAt)
                .ThenByDescending(r => r.Id)
                .Select(r => new
                {
                    r.Id,
                    r.UserId,
                    UserName = !string.IsNullOrWhiteSpace(r.UserName) ? r.UserName : "Verified Guest",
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

            var averageRating = allReviews.Count > 0 ? Math.Round(allReviews.Average(r => r.Rating), 2) : 0.0;
            var ratingCounts = new Dictionary<int, int>
            {
                [5] = allReviews.Count(r => r.Rating == 5),
                [4] = allReviews.Count(r => r.Rating == 4),
                [3] = allReviews.Count(r => r.Rating == 3),
                [2] = allReviews.Count(r => r.Rating == 2),
                [1] = allReviews.Count(r => r.Rating == 1),
            };
            var categories = allReviews
                .Select(r => r.RoomCategory)
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(c => c)
                .ToList();

            var filtered = allReviews.AsEnumerable();

            if (rating.HasValue && rating.Value >= 1 && rating.Value <= 5)
            {
                filtered = filtered.Where(r => r.Rating == rating.Value);
            }
            else if (minRating.HasValue && minRating.Value >= 1 && minRating.Value <= 5)
            {
                filtered = filtered.Where(r => r.Rating >= minRating.Value);
            }

            if (!string.IsNullOrWhiteSpace(category) && !category.Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                var catTerm = category.Trim();
                filtered = filtered.Where(r => r.RoomCategory.Equals(catTerm, StringComparison.OrdinalIgnoreCase));
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLowerInvariant();
                filtered = filtered.Where(r =>
                    r.UserName.ToLowerInvariant().Contains(term) ||
                    r.Comment.ToLowerInvariant().Contains(term) ||
                    r.RoomName.ToLowerInvariant().Contains(term) ||
                    r.RoomCategory.ToLowerInvariant().Contains(term) ||
                    r.RoomNumber.ToString().Contains(term));
            }

            var filteredList = filtered.ToList();

            return Ok(new
            {
                averageRating,
                totalReviews = allReviews.Count,
                filteredCount = filteredList.Count,
                ratingCounts,
                categories,
                reviews = filteredList
            });
        }
    }
}
