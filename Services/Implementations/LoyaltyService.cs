using System.Text.Json;
using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.DTOs.Loyalty;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Entities.Authorization;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Services.Implementations
{
    public sealed class LoyaltyService(
        ApplicationDbContext dbContext,
        UserManager<ApplicationUser> userManager,
        INotificationDispatcher notificationDispatcher,
        IAuditService auditService,
        ILogger<LoyaltyService> logger) : ILoyaltyService
    {
        private const string ProgramSettingsKey = "LoyaltyProgramConfig";

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true
        };

        private static readonly string[] CanonicalTierOrder = ["Guest", "Silver", "Gold", "Platinum", "VIP"];

        private readonly ApplicationDbContext _dbContext = dbContext;
        private readonly UserManager<ApplicationUser> _userManager = userManager;
        private readonly INotificationDispatcher _notificationDispatcher = notificationDispatcher;
        private readonly IAuditService _auditService = auditService;
        private readonly ILogger<LoyaltyService> _logger = logger;

        public static LoyaltyProgramSettingsDto CreateDefaultProgramSettings() => new()
        {
            BasePointsPer1000Bdt = 10,
            BdtPerPointRedeem = 1.0m,
            MaxRedeemPercentage = 50,
            MinRedeemPoints = 100,
            FrontDeskGoodwillCap = 500,
            Tiers =
            [
                new LoyaltyTierRuleDto
                {
                    Name = "Guest",
                    Label = "Standard Member",
                    MinLifetimePoints = 0,
                    MinCompletedStays = 0,
                    DiscountPercentage = 0,
                    EarnMultiplier = 1.0m,
                    IsVipTier = false,
                    ManualOnly = false,
                    Perks =
                    [
                        "Saved room, bed, and floor preferences",
                        "Earn 10 points per ৳1,000 spent on completed stays",
                        "Redeem points at online checkout (1 pt = ৳1)"
                    ]
                },
                new LoyaltyTierRuleDto
                {
                    Name = "Silver",
                    Label = "Silver Member",
                    MinLifetimePoints = 1000,
                    MinCompletedStays = 2,
                    DiscountPercentage = 5,
                    EarnMultiplier = 1.1m,
                    IsVipTier = false,
                    ManualOnly = false,
                    Perks =
                    [
                        "5% automatic member discount on stays",
                        "1.1x loyalty points earn multiplier",
                        "Priority room allocation & waitlist"
                    ]
                },
                new LoyaltyTierRuleDto
                {
                    Name = "Gold",
                    Label = "Gold VIP",
                    MinLifetimePoints = 3000,
                    MinCompletedStays = 5,
                    DiscountPercentage = 10,
                    EarnMultiplier = 1.25m,
                    IsVipTier = true,
                    ManualOnly = false,
                    Perks =
                    [
                        "10% automatic VIP member discount on stays",
                        "1.25x loyalty points earn multiplier",
                        "Priority check-in & complimentary late check-out (subject to availability)",
                        "Welcome in-room hospitality amenity"
                    ]
                },
                new LoyaltyTierRuleDto
                {
                    Name = "Platinum",
                    Label = "Platinum Elite VIP",
                    MinLifetimePoints = 7500,
                    MinCompletedStays = 10,
                    DiscountPercentage = 15,
                    EarnMultiplier = 1.5m,
                    IsVipTier = true,
                    ManualOnly = false,
                    Perks =
                    [
                        "15% automatic Elite discount on stays",
                        "1.5x loyalty points earn multiplier",
                        "Complimentary 1-tier room upgrade upon availability",
                        "Guaranteed priority check-in & flexible late check-out"
                    ]
                },
                new LoyaltyTierRuleDto
                {
                    Name = "VIP",
                    Label = "Executive / Invited VIP",
                    MinLifetimePoints = 0,
                    MinCompletedStays = 0,
                    DiscountPercentage = 20,
                    EarnMultiplier = 2.0m,
                    IsVipTier = true,
                    ManualOnly = true,
                    Perks =
                    [
                        "20% Executive VIP privilege discount on stays",
                        "2.0x loyalty points earn multiplier",
                        "Protected VIP status with custom hospitality instructions",
                        "Dedicated concierge attention & highest upgrade priority"
                    ]
                }
            ]
        };

        public string NormalizeTier(string? tier)
        {
            if (string.IsNullOrWhiteSpace(tier)) return "Guest";
            var match = CanonicalTierOrder.FirstOrDefault(t => t.Equals(tier.Trim(), StringComparison.OrdinalIgnoreCase));
            return match ?? "Guest";
        }

        public bool IsVipStatus(string? tier, bool isVipOverride)
        {
            if (isVipOverride) return true;
            var normalized = NormalizeTier(tier);
            return normalized.Equals("Gold", StringComparison.OrdinalIgnoreCase) ||
                   normalized.Equals("Platinum", StringComparison.OrdinalIgnoreCase) ||
                   normalized.Equals("VIP", StringComparison.OrdinalIgnoreCase);
        }

        public async Task<LoyaltyProgramSettingsDto> GetProgramSettingsAsync(CancellationToken cancellationToken = default)
        {
            var setting = await _dbContext.SystemSettings
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.Key == ProgramSettingsKey, cancellationToken);

            var defaults = CreateDefaultProgramSettings();
            if (setting is null || string.IsNullOrWhiteSpace(setting.Value))
            {
                return defaults;
            }

            try
            {
                var parsed = JsonSerializer.Deserialize<LoyaltyProgramSettingsDto>(setting.Value, JsonOptions);
                if (parsed is null || parsed.Tiers.Count == 0)
                {
                    return defaults;
                }

                return MergeWithDefaults(parsed, defaults);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Invalid LoyaltyProgramConfig JSON in SystemSettings; falling back to defaults.");
                return defaults;
            }
        }

        public async Task<LoyaltyProgramSettingsDto> UpdateProgramSettingsAsync(
            LoyaltyProgramSettingsDto settings,
            string? actorUserId,
            CancellationToken cancellationToken = default)
        {
            var normalized = MergeWithDefaults(settings, CreateDefaultProgramSettings());
            var json = JsonSerializer.Serialize(normalized, JsonOptions);

            var row = await _dbContext.SystemSettings
                .FirstOrDefaultAsync(s => s.Key == ProgramSettingsKey, cancellationToken);

            if (row is null)
            {
                row = new SystemSetting
                {
                    Key = ProgramSettingsKey,
                    Value = json,
                    UpdatedAt = DateTime.UtcNow
                };
                _dbContext.SystemSettings.Add(row);
            }
            else
            {
                row.Value = json;
                row.UpdatedAt = DateTime.UtcNow;
            }

            await _dbContext.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                action: "UpdateLoyaltyProgram",
                category: "Guests",
                entityName: "SystemSetting",
                entityId: ProgramSettingsKey,
                details: $"Updated VIP & Loyalty program rules (Base {normalized.BasePointsPer1000Bdt} pts/৳1,000, MaxRedeem {normalized.MaxRedeemPercentage}%)",
                actorId: actorUserId);

            return normalized;
        }

        public async Task<UserProfile> EnsureMemberProfileAsync(string userId, CancellationToken cancellationToken = default)
        {
            var profile = await _dbContext.UserProfiles.FirstOrDefaultAsync(p => p.UserId == userId, cancellationToken);
            var changed = false;

            if (profile is null)
            {
                var user = await _userManager.FindByIdAsync(userId);
                profile = new UserProfile
                {
                    UserId = userId,
                    PreferredName = user?.FullName,
                    LoyaltyTier = "Guest",
                    MembershipNumber = GenerateMembershipNumber()
                };
                _dbContext.UserProfiles.Add(profile);
                changed = true;
            }
            else
            {
                if (string.IsNullOrWhiteSpace(profile.MembershipNumber))
                {
                    profile.MembershipNumber = GenerateMembershipNumber();
                    changed = true;
                }

                var canonicalTier = NormalizeTier(profile.LoyaltyTier);
                if (!string.Equals(profile.LoyaltyTier, canonicalTier, StringComparison.Ordinal))
                {
                    profile.LoyaltyTier = canonicalTier;
                    changed = true;
                }

                if (canonicalTier == "VIP" && !profile.IsVipOverride)
                {
                    profile.IsVipOverride = true;
                    changed = true;
                }

                if (profile.LifetimePoints < profile.LoyaltyPoints)
                {
                    profile.LifetimePoints = profile.LoyaltyPoints;
                    changed = true;
                }
            }

            if (changed)
            {
                profile.UpdatedAt = DateTime.UtcNow;
                await _dbContext.SaveChangesAsync(cancellationToken);
            }

            return profile;
        }

        public async Task<LoyaltyMemberSummaryDto> GetMemberSummaryAsync(string userId, CancellationToken cancellationToken = default)
        {
            var profile = await EnsureMemberProfileAsync(userId, cancellationToken);
            var program = await GetProgramSettingsAsync(cancellationToken);
            var completedStays = await _dbContext.Bookings
                .AsNoTracking()
                .CountAsync(b => b.UserId == userId && b.Status == BookingStatus.Completed, cancellationToken);

            var currentTier = NormalizeTier(profile.LoyaltyTier);
            var tierRule = GetTierRule(program, currentTier);
            var isVip = IsVipStatus(currentTier, profile.IsVipOverride);

            var (nextTier, ptsToNext, staysToNext, progressPct) =
                ComputeNextTierProgress(program, currentTier, profile.LifetimePoints, completedStays, profile.IsVipOverride);

            var recentTransactions = await GetUserTransactionsAsync(userId, 20, cancellationToken);

            return new LoyaltyMemberSummaryDto
            {
                UserId = userId,
                MembershipNumber = profile.MembershipNumber ?? string.Empty,
                LoyaltyTier = currentTier,
                IsVip = isVip,
                IsVipOverride = profile.IsVipOverride,
                VipNotes = profile.VipNotes,
                LoyaltyPoints = profile.LoyaltyPoints,
                LifetimePoints = profile.LifetimePoints,
                CompletedStays = completedStays,
                DiscountPercentage = tierRule.DiscountPercentage,
                EarnMultiplier = tierRule.EarnMultiplier,
                NextTier = nextTier,
                PointsToNextTier = ptsToNext,
                StaysToNextTier = staysToNext,
                ProgressPercentage = progressPct,
                ActivePerks = tierRule.Perks,
                Program = program,
                RecentTransactions = recentTransactions
            };
        }

        public async Task<List<LoyaltyTransactionDto>> GetUserTransactionsAsync(string userId, int limit = 25, CancellationToken cancellationToken = default)
        {
            return await _dbContext.LoyaltyTransactions
                .AsNoTracking()
                .Where(t => t.UserId == userId)
                .OrderByDescending(t => t.CreatedAt)
                .Take(Math.Clamp(limit, 1, 100))
                .Select(t => new LoyaltyTransactionDto
                {
                    Id = t.Id,
                    BookingId = t.BookingId,
                    TransactionType = t.TransactionType,
                    PointsDelta = t.PointsDelta,
                    BalanceAfter = t.BalanceAfter,
                    Description = t.Description,
                    CreatedAt = t.CreatedAt
                })
                .ToListAsync(cancellationToken);
        }

        public async Task<LoyaltyCheckoutQuoteDto> CalculateCheckoutQuoteAsync(
            string userId,
            int roomSubtotal,
            int offerDiscountPercentage,
            int requestedPointsToRedeem,
            CancellationToken cancellationToken = default)
        {
            var profile = await EnsureMemberProfileAsync(userId, cancellationToken);
            var program = await GetProgramSettingsAsync(cancellationToken);

            var safeSubtotal = Math.Max(0, roomSubtotal);
            var safeOfferPct = Math.Clamp(offerDiscountPercentage, 0, 100);
            var tierName = NormalizeTier(profile.LoyaltyTier);
            var tierRule = GetTierRule(program, tierName);
            var tierPct = Math.Clamp(tierRule.DiscountPercentage, 0, 100);

            var offerDiscountAmount = safeOfferPct > 0 ? (int)Math.Round(safeSubtotal * (safeOfferPct / 100m)) : 0;
            var tierDiscountAmount = tierPct > 0 ? (int)Math.Round(safeSubtotal * (tierPct / 100m)) : 0;

            // Non-stackable: best discount wins (ties favor existing Offer so Offer attribution remains intact)
            string discountSource = "None";
            int appliedPct = 0;
            int appliedDiscountAmount = 0;

            if (tierPct > safeOfferPct && tierDiscountAmount > 0)
            {
                discountSource = "LoyaltyTier";
                appliedPct = tierPct;
                appliedDiscountAmount = tierDiscountAmount;
            }
            else if (safeOfferPct > 0 && offerDiscountAmount > 0)
            {
                discountSource = "Offer";
                appliedPct = safeOfferPct;
                appliedDiscountAmount = offerDiscountAmount;
            }

            var subtotalAfterDiscount = Math.Max(0, safeSubtotal - appliedDiscountAmount);

            // Points redemption capped by MaxRedeemPercentage and minimum BDT 10 online gateway floor
            var maxRedeemValueBdt = (int)Math.Floor(subtotalAfterDiscount * (program.MaxRedeemPercentage / 100m));
            if (subtotalAfterDiscount >= 10)
            {
                maxRedeemValueBdt = Math.Min(maxRedeemValueBdt, subtotalAfterDiscount - 10);
            }
            else
            {
                maxRedeemValueBdt = 0;
            }

            var maxRedeemByCap = program.BdtPerPointRedeem > 0
                ? (int)Math.Floor(maxRedeemValueBdt / program.BdtPerPointRedeem)
                : 0;

            var maxRedeemablePoints = Math.Max(0, Math.Min(profile.LoyaltyPoints, maxRedeemByCap));
            if (maxRedeemablePoints < program.MinRedeemPoints)
            {
                maxRedeemablePoints = 0;
            }

            var actualRedeemedPoints = 0;
            if (requestedPointsToRedeem >= program.MinRedeemPoints && maxRedeemablePoints >= program.MinRedeemPoints)
            {
                actualRedeemedPoints = Math.Clamp(requestedPointsToRedeem, program.MinRedeemPoints, maxRedeemablePoints);
            }

            var pointsDiscountAmount = (int)Math.Round(actualRedeemedPoints * program.BdtPerPointRedeem);
            var finalTotal = Math.Max(0, subtotalAfterDiscount - pointsDiscountAmount);
            var estimatedEarn = ComputePointsToEarn(finalTotal, tierRule, program);

            return new LoyaltyCheckoutQuoteDto
            {
                LoyaltyTier = tierName,
                IsVip = IsVipStatus(tierName, profile.IsVipOverride),
                MembershipNumber = profile.MembershipNumber ?? string.Empty,
                AvailablePoints = profile.LoyaltyPoints,
                RoomSubtotal = safeSubtotal,
                OfferDiscountPercentage = safeOfferPct,
                OfferDiscountAmount = offerDiscountAmount,
                TierDiscountPercentage = tierPct,
                TierDiscountAmount = tierDiscountAmount,
                AppliedDiscountSource = discountSource,
                AppliedDiscountPercentage = appliedPct,
                AppliedDiscountAmount = appliedDiscountAmount,
                SubtotalAfterBestDiscount = subtotalAfterDiscount,
                MaxRedeemablePoints = maxRedeemablePoints,
                MinRedeemPoints = program.MinRedeemPoints,
                BdtPerPointRedeem = program.BdtPerPointRedeem,
                PointsRedeemed = actualRedeemedPoints,
                PointsDiscountAmount = pointsDiscountAmount,
                FinalPayableTotal = finalTotal,
                EstimatedPointsToEarn = estimatedEarn
            };
        }

        public async Task RedeemPointsForBookingAsync(
            Booking booking,
            int pointsToRedeem,
            string? actorUserId,
            CancellationToken cancellationToken = default)
        {
            if (pointsToRedeem <= 0 || string.IsNullOrWhiteSpace(booking.UserId))
            {
                return;
            }

            var alreadyRedeemed = await _dbContext.LoyaltyTransactions
                .AnyAsync(t => t.BookingId == booking.Id && t.TransactionType == "Redeem", cancellationToken);
            if (alreadyRedeemed)
            {
                return;
            }

            var profile = await EnsureMemberProfileAsync(booking.UserId, cancellationToken);
            if (profile.LoyaltyPoints < pointsToRedeem)
            {
                throw new InvalidOperationException("Insufficient loyalty points balance for redemption.");
            }

            profile.LoyaltyPoints -= pointsToRedeem;
            profile.UpdatedAt = DateTime.UtcNow;

            var confNumber = $"VEL-{booking.Id.ToString()[..8].ToUpperInvariant()}";
            _dbContext.LoyaltyTransactions.Add(new LoyaltyTransaction
            {
                UserId = booking.UserId,
                BookingId = booking.Id,
                TransactionType = "Redeem",
                PointsDelta = -pointsToRedeem,
                BalanceAfter = profile.LoyaltyPoints,
                Description = $"Redeemed {pointsToRedeem:N0} pts for booking {confNumber}",
                CreatedByUserId = actorUserId ?? booking.UserId,
                CreatedAt = DateTime.UtcNow
            });

            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        public async Task RefundPointsForBookingAsync(
            Booking booking,
            string reason,
            string? actorUserId,
            CancellationToken cancellationToken = default)
        {
            if (booking.PointsRedeemed <= 0 || string.IsNullOrWhiteSpace(booking.UserId))
            {
                return;
            }

            var hasRedeem = await _dbContext.LoyaltyTransactions
                .AnyAsync(t => t.BookingId == booking.Id && t.TransactionType == "Redeem", cancellationToken);
            if (!hasRedeem)
            {
                return;
            }

            var alreadyRefunded = await _dbContext.LoyaltyTransactions
                .AnyAsync(t => t.BookingId == booking.Id && t.TransactionType == "Refund", cancellationToken);
            if (alreadyRefunded)
            {
                return;
            }

            var profile = await EnsureMemberProfileAsync(booking.UserId, cancellationToken);
            profile.LoyaltyPoints += booking.PointsRedeemed;
            profile.UpdatedAt = DateTime.UtcNow;

            var confNumber = $"VEL-{booking.Id.ToString()[..8].ToUpperInvariant()}";
            _dbContext.LoyaltyTransactions.Add(new LoyaltyTransaction
            {
                UserId = booking.UserId,
                BookingId = booking.Id,
                TransactionType = "Refund",
                PointsDelta = booking.PointsRedeemed,
                BalanceAfter = profile.LoyaltyPoints,
                Description = $"Refunded {booking.PointsRedeemed:N0} redeemed pts ({reason}) for {confNumber}",
                CreatedByUserId = actorUserId,
                CreatedAt = DateTime.UtcNow
            });

            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        public async Task<(int PointsEarned, string? PromotedToTier)> AwardStayPointsAsync(
            Booking booking,
            string? actorUserId,
            CancellationToken cancellationToken = default)
        {
            if (booking.Status != BookingStatus.Completed || string.IsNullOrWhiteSpace(booking.UserId))
            {
                return (0, null);
            }

            // Verify booking has payment settled
            var hasFolioPayments = await _dbContext.FolioPayments
                .AsNoTracking()
                .AnyAsync(p => p.BookingId == booking.Id && p.TransactionType != "Refund" && p.Amount > 0m, cancellationToken);

            var isWebsiteLegacyPaid = string.Equals(booking.BookingSource, "Website", StringComparison.OrdinalIgnoreCase) &&
                                      booking.TotalPrice > 0;

            if (!booking.PaidAt.HasValue && !hasFolioPayments && !isWebsiteLegacyPaid)
            {
                return (0, null);
            }

            // Never award guest loyalty points to staff proxy accounts from walk-ins without guest email
            var guestUser = await _userManager.FindByIdAsync(booking.UserId);
            if (guestUser is null || !await _userManager.IsInRoleAsync(guestUser, Roles.Guest))
            {
                return (0, null);
            }

            var alreadyEarned = booking.PointsEarned > 0 || await _dbContext.LoyaltyTransactions
                .AnyAsync(t => t.BookingId == booking.Id && t.TransactionType == "Earn", cancellationToken);
            if (alreadyEarned)
            {
                return (0, null);
            }

            var profile = await EnsureMemberProfileAsync(booking.UserId, cancellationToken);
            var program = await GetProgramSettingsAsync(cancellationToken);
            var currentTier = NormalizeTier(profile.LoyaltyTier);
            var tierRule = GetTierRule(program, currentTier);

            var eligibleSpend = Math.Max(0, booking.TotalPrice);
            var pointsEarned = ComputePointsToEarn(eligibleSpend, tierRule, program);
            if (pointsEarned <= 0)
            {
                return (0, null);
            }

            profile.LoyaltyPoints += pointsEarned;
            profile.LifetimePoints += pointsEarned;
            profile.UpdatedAt = DateTime.UtcNow;
            booking.PointsEarned = pointsEarned;

            var confNumber = $"VEL-{booking.Id.ToString()[..8].ToUpperInvariant()}";
            _dbContext.LoyaltyTransactions.Add(new LoyaltyTransaction
            {
                UserId = booking.UserId,
                BookingId = booking.Id,
                TransactionType = "Earn",
                PointsDelta = pointsEarned,
                BalanceAfter = profile.LoyaltyPoints,
                Description = $"Earned {pointsEarned:N0} pts for completed stay {confNumber} ({currentTier} {tierRule.EarnMultiplier:0.##}x)",
                CreatedByUserId = actorUserId,
                CreatedAt = DateTime.UtcNow
            });

            // Auto-evaluate upward tier progression unless VIP executive lock is active
            string? promotedTo = null;
            if (!profile.IsVipOverride && !currentTier.Equals("VIP", StringComparison.OrdinalIgnoreCase))
            {
                var completedStays = await _dbContext.Bookings
                    .AsNoTracking()
                    .CountAsync(b => b.UserId == booking.UserId && b.Status == BookingStatus.Completed, cancellationToken);
                // Ensure current booking is counted even if saved prior/in same context
                if (completedStays < 1) completedStays = 1;

                var bestEligibleTier = ResolveHighestEarnedTier(program, profile.LifetimePoints, completedStays);
                if (GetTierRank(bestEligibleTier) > GetTierRank(currentTier))
                {
                    profile.LoyaltyTier = bestEligibleTier;
                    profile.TierUpdatedAt = DateTime.UtcNow;
                    promotedTo = bestEligibleTier;
                }
            }

            await _dbContext.SaveChangesAsync(cancellationToken);

            await _notificationDispatcher.DispatchToUserAsync(
                booking.UserId,
                new NotificationDispatchRequest(
                    Title: promotedTo is not null
                        ? $"Loyalty Upgrade: Welcome to {promotedTo}!"
                        : $"+{pointsEarned:N0} Loyalty Points Earned",
                    Message: promotedTo is not null
                        ? $"You earned {pointsEarned:N0} points from stay {confNumber} and unlocked {promotedTo} tier benefits!"
                        : $"Thank you for staying at Hotel Velora! {pointsEarned:N0} loyalty points were added from stay {confNumber}.",
                    Type: "loyalty",
                    Link: "/profile"
                ),
                NotificationCategory.BookingUpdates,
                saveToDatabase: true,
                cancellationToken: cancellationToken);

            return (pointsEarned, promotedTo);
        }

        public async Task<(UserProfile Profile, LoyaltyTransaction? Transaction)> AdjustGuestLoyaltyAsync(
            string targetUserId,
            AdjustGuestLoyaltyRequestDto dto,
            string actorUserId,
            bool actorIsAdmin,
            CancellationToken cancellationToken = default)
        {
            var user = await _userManager.FindByIdAsync(targetUserId)
                ?? throw new KeyNotFoundException("Guest account not found.");

            var program = await GetProgramSettingsAsync(cancellationToken);
            var profile = await EnsureMemberProfileAsync(targetUserId, cancellationToken);
            var oldTier = profile.LoyaltyTier;
            var oldPoints = profile.LoyaltyPoints;

            // Real-hotel permission guard:
            // FrontDeskManager can edit VipNotes, promote/update guest recognition (up to Goodwill cap bonus points),
            // whereas deductions, exact balance overrides, and exceeding goodwill cap require Admin/SuperAdmin.
            if (!actorIsAdmin)
            {
                if (dto.SetExactPoints.HasValue)
                {
                    throw new UnauthorizedAccessException("Only Admin or SuperAdmin can overwrite exact loyalty point balances.");
                }

                if (dto.PointsDelta.HasValue)
                {
                    if (dto.PointsDelta.Value < 0)
                    {
                        throw new UnauthorizedAccessException("Only Admin or SuperAdmin can deduct loyalty points.");
                    }

                    if (dto.PointsDelta.Value > program.FrontDeskGoodwillCap)
                    {
                        throw new UnauthorizedAccessException(
                            $"Front Desk goodwill adjustments are capped at {program.FrontDeskGoodwillCap} points per transaction. Request Admin approval for higher amounts.");
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(dto.LoyaltyTier))
            {
                var nextTier = NormalizeTier(dto.LoyaltyTier);
                if (!actorIsAdmin && GetTierRank(nextTier) < GetTierRank(profile.LoyaltyTier))
                {
                    throw new UnauthorizedAccessException("Only Admin or SuperAdmin can downgrade a member's loyalty tier.");
                }

                if (!string.Equals(profile.LoyaltyTier, nextTier, StringComparison.Ordinal))
                {
                    profile.LoyaltyTier = nextTier;
                    profile.TierUpdatedAt = DateTime.UtcNow;
                }

                profile.IsVipOverride = dto.IsVipOverride ?? (nextTier == "VIP");
            }
            else if (dto.IsVipOverride.HasValue)
            {
                if (!actorIsAdmin && !dto.IsVipOverride.Value && profile.IsVipOverride)
                {
                    throw new UnauthorizedAccessException("Only Admin or SuperAdmin can remove a protected VIP override.");
                }
                profile.IsVipOverride = dto.IsVipOverride.Value;
                if (dto.IsVipOverride.Value && GetTierRank(profile.LoyaltyTier) < GetTierRank("Gold"))
                {
                    profile.LoyaltyTier = "VIP";
                    profile.TierUpdatedAt = DateTime.UtcNow;
                }
            }

            if (dto.VipNotes is not null)
            {
                profile.VipNotes = string.IsNullOrWhiteSpace(dto.VipNotes) ? null : dto.VipNotes.Trim();
            }

            LoyaltyTransaction? txn = null;
            var delta = 0;

            if (dto.SetExactPoints.HasValue)
            {
                var targetPoints = Math.Max(0, dto.SetExactPoints.Value);
                delta = targetPoints - profile.LoyaltyPoints;
                profile.LoyaltyPoints = targetPoints;
                if (delta > 0)
                {
                    profile.LifetimePoints += delta;
                }
            }
            else if (dto.PointsDelta.HasValue && dto.PointsDelta.Value != 0)
            {
                delta = dto.PointsDelta.Value;
                profile.LoyaltyPoints = Math.Max(0, profile.LoyaltyPoints + delta);
                if (delta > 0)
                {
                    profile.LifetimePoints += delta;
                }
            }

            if (delta != 0)
            {
                var reasonText = string.IsNullOrWhiteSpace(dto.Reason)
                    ? (delta > 0 ? "Service goodwill / manual bonus" : "Manual balance adjustment")
                    : dto.Reason.Trim();

                txn = new LoyaltyTransaction
                {
                    UserId = targetUserId,
                    TransactionType = delta > 0 ? "Bonus" : "Adjust",
                    PointsDelta = delta,
                    BalanceAfter = profile.LoyaltyPoints,
                    Description = reasonText,
                    CreatedByUserId = actorUserId,
                    CreatedAt = DateTime.UtcNow
                };
                _dbContext.LoyaltyTransactions.Add(txn);
            }

            profile.UpdatedAt = DateTime.UtcNow;
            await _dbContext.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                action: "UpdateGuestLoyalty",
                category: "Guests",
                entityName: "UserProfile",
                entityId: targetUserId,
                details: $"Updated {user.FullName} loyalty: Tier '{oldTier}' -> '{profile.LoyaltyTier}', Points {oldPoints} -> {profile.LoyaltyPoints}" +
                         (string.IsNullOrWhiteSpace(dto.Reason) ? string.Empty : $" (Reason: {dto.Reason.Trim()})"),
                actorId: actorUserId);

            return (profile, txn);
        }

        private static int ComputePointsToEarn(int eligibleAmountBdt, LoyaltyTierRuleDto tierRule, LoyaltyProgramSettingsDto program)
        {
            if (eligibleAmountBdt <= 0 || program.BasePointsPer1000Bdt <= 0)
            {
                return 0;
            }

            var rawPoints = (eligibleAmountBdt / 1000m) * program.BasePointsPer1000Bdt * Math.Max(1.0m, tierRule.EarnMultiplier);
            return Math.Max(1, (int)Math.Round(rawPoints, MidpointRounding.AwayFromZero));
        }

        private static LoyaltyTierRuleDto GetTierRule(LoyaltyProgramSettingsDto program, string tierName)
        {
            return program.Tiers.FirstOrDefault(t => t.Name.Equals(tierName, StringComparison.OrdinalIgnoreCase))
                   ?? program.Tiers.FirstOrDefault()
                   ?? CreateDefaultProgramSettings().Tiers[0];
        }

        private static string ResolveHighestEarnedTier(LoyaltyProgramSettingsDto program, int lifetimePoints, int completedStays)
        {
            var autoTiers = program.Tiers
                .Where(t => !t.ManualOnly)
                .OrderByDescending(t => GetTierRank(t.Name))
                .ToList();

            foreach (var rule in autoTiers)
            {
                if (rule.Name == "Guest") return "Guest";
                if (lifetimePoints >= rule.MinLifetimePoints || completedStays >= rule.MinCompletedStays)
                {
                    return rule.Name;
                }
            }

            return "Guest";
        }

        private static (string? NextTier, int PointsToNext, int StaysToNext, int ProgressPercentage) ComputeNextTierProgress(
            LoyaltyProgramSettingsDto program,
            string currentTier,
            int lifetimePoints,
            int completedStays,
            bool isVipOverride)
        {
            if (isVipOverride || currentTier == "VIP" || currentTier == "Platinum")
            {
                return (null, 0, 0, 100);
            }

            var currentRank = GetTierRank(currentTier);
            var nextRule = program.Tiers
                .Where(t => !t.ManualOnly && GetTierRank(t.Name) > currentRank)
                .OrderBy(t => GetTierRank(t.Name))
                .FirstOrDefault();

            if (nextRule is null)
            {
                return (null, 0, 0, 100);
            }

            var ptsRemaining = Math.Max(0, nextRule.MinLifetimePoints - lifetimePoints);
            var staysRemaining = Math.Max(0, nextRule.MinCompletedStays - completedStays);

            var ptsPct = nextRule.MinLifetimePoints > 0
                ? Math.Min(100, (int)Math.Round((lifetimePoints * 100m) / nextRule.MinLifetimePoints))
                : 100;
            var staysPct = nextRule.MinCompletedStays > 0
                ? Math.Min(100, (int)Math.Round((completedStays * 100m) / nextRule.MinCompletedStays))
                : 100;

            return (nextRule.Name, ptsRemaining, staysRemaining, Math.Max(ptsPct, staysPct));
        }

        private static int GetTierRank(string? tierName) => (tierName ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "vip" => 4,
            "platinum" => 3,
            "gold" => 2,
            "silver" => 1,
            _ => 0
        };

        private static LoyaltyProgramSettingsDto MergeWithDefaults(LoyaltyProgramSettingsDto input, LoyaltyProgramSettingsDto defaults)
        {
            var mergedTiers = new List<LoyaltyTierRuleDto>();
            foreach (var defaultTier in defaults.Tiers)
            {
                var found = input.Tiers.FirstOrDefault(t => t.Name.Equals(defaultTier.Name, StringComparison.OrdinalIgnoreCase));
                if (found is null)
                {
                    mergedTiers.Add(defaultTier);
                    continue;
                }

                mergedTiers.Add(new LoyaltyTierRuleDto
                {
                    Name = defaultTier.Name,
                    Label = string.IsNullOrWhiteSpace(found.Label) ? defaultTier.Label : found.Label.Trim(),
                    MinLifetimePoints = defaultTier.ManualOnly ? 0 : Math.Max(0, found.MinLifetimePoints),
                    MinCompletedStays = defaultTier.ManualOnly ? 0 : Math.Max(0, found.MinCompletedStays),
                    DiscountPercentage = Math.Clamp(found.DiscountPercentage, 0, 50),
                    EarnMultiplier = Math.Clamp(found.EarnMultiplier, 1.0m, 5.0m),
                    IsVipTier = defaultTier.Name is "Gold" or "Platinum" or "VIP",
                    ManualOnly = defaultTier.ManualOnly,
                    Perks = found.Perks is { Count: > 0 } ? found.Perks.Where(p => !string.IsNullOrWhiteSpace(p)).ToList() : defaultTier.Perks
                });
            }

            return new LoyaltyProgramSettingsDto
            {
                BasePointsPer1000Bdt = Math.Clamp(input.BasePointsPer1000Bdt, 1, 500),
                BdtPerPointRedeem = Math.Clamp(input.BdtPerPointRedeem, 0.1m, 100m),
                MaxRedeemPercentage = Math.Clamp(input.MaxRedeemPercentage, 5, 90),
                MinRedeemPoints = Math.Clamp(input.MinRedeemPoints, 1, 10000),
                FrontDeskGoodwillCap = Math.Clamp(input.FrontDeskGoodwillCap, 0, 10000),
                Tiers = mergedTiers
            };
        }

        private static string GenerateMembershipNumber() =>
            $"VEL-LOY-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";
    }
}
