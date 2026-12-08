using Hotel_Management_System_Backend_dotNet.DTOs.Loyalty;
using Hotel_Management_System_Backend_dotNet.Entities;

namespace Hotel_Management_System_Backend_dotNet.Services.Interfaces
{
    public interface ILoyaltyService
    {
        Task<LoyaltyProgramSettingsDto> GetProgramSettingsAsync(CancellationToken cancellationToken = default);
        Task<LoyaltyProgramSettingsDto> UpdateProgramSettingsAsync(LoyaltyProgramSettingsDto settings, string? actorUserId, CancellationToken cancellationToken = default);
        Task<UserProfile> EnsureMemberProfileAsync(string userId, CancellationToken cancellationToken = default);
        Task<LoyaltyMemberSummaryDto> GetMemberSummaryAsync(string userId, CancellationToken cancellationToken = default);
        Task<List<LoyaltyTransactionDto>> GetUserTransactionsAsync(string userId, int limit = 25, CancellationToken cancellationToken = default);
        Task<LoyaltyCheckoutQuoteDto> CalculateCheckoutQuoteAsync(string userId, int roomSubtotal, int offerDiscountPercentage, int requestedPointsToRedeem, CancellationToken cancellationToken = default);
        Task RedeemPointsForBookingAsync(Booking booking, int pointsToRedeem, string? actorUserId, CancellationToken cancellationToken = default);
        Task RefundPointsForBookingAsync(Booking booking, string reason, string? actorUserId, CancellationToken cancellationToken = default);
        Task<(int PointsEarned, string? PromotedToTier)> AwardStayPointsAsync(Booking booking, string? actorUserId, CancellationToken cancellationToken = default);
        Task<(UserProfile Profile, LoyaltyTransaction? Transaction)> AdjustGuestLoyaltyAsync(
            string targetUserId,
            AdjustGuestLoyaltyRequestDto dto,
            string actorUserId,
            bool actorIsAdmin,
            CancellationToken cancellationToken = default);
        string NormalizeTier(string? tier);
        bool IsVipStatus(string? tier, bool isVipOverride);
    }
}
