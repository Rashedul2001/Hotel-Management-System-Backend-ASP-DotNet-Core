namespace Hotel_Management_System_Backend_dotNet.DTOs.Loyalty
{
    public sealed class LoyaltyTierRuleDto
    {
        public string Name { get; set; } = "Guest"; // Guest | Silver | Gold | Platinum | VIP
        public string Label { get; set; } = string.Empty;
        public int MinLifetimePoints { get; set; }
        public int MinCompletedStays { get; set; }
        public int DiscountPercentage { get; set; }
        public decimal EarnMultiplier { get; set; } = 1.0m;
        public bool IsVipTier { get; set; }
        public bool ManualOnly { get; set; }
        public List<string> Perks { get; set; } = [];
    }

    public sealed class LoyaltyProgramSettingsDto
    {
        public int BasePointsPer1000Bdt { get; set; } = 10;
        public decimal BdtPerPointRedeem { get; set; } = 1.0m;
        public int MaxRedeemPercentage { get; set; } = 50;
        public int MinRedeemPoints { get; set; } = 100;
        public int FrontDeskGoodwillCap { get; set; } = 500;
        public List<LoyaltyTierRuleDto> Tiers { get; set; } = [];
    }

    public sealed class LoyaltyTransactionDto
    {
        public Guid Id { get; set; }
        public Guid? BookingId { get; set; }
        public string TransactionType { get; set; } = "Earn";
        public int PointsDelta { get; set; }
        public int BalanceAfter { get; set; }
        public string Description { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
    }

    public sealed class LoyaltyMemberSummaryDto
    {
        public string UserId { get; set; } = string.Empty;
        public string MembershipNumber { get; set; } = string.Empty;
        public string LoyaltyTier { get; set; } = "Guest";
        public bool IsVip { get; set; }
        public bool IsVipOverride { get; set; }
        public string? VipNotes { get; set; }
        public int LoyaltyPoints { get; set; }
        public int LifetimePoints { get; set; }
        public int CompletedStays { get; set; }
        public int DiscountPercentage { get; set; }
        public decimal EarnMultiplier { get; set; }
        public string? NextTier { get; set; }
        public int PointsToNextTier { get; set; }
        public int StaysToNextTier { get; set; }
        public int ProgressPercentage { get; set; }
        public List<string> ActivePerks { get; set; } = [];
        public LoyaltyProgramSettingsDto Program { get; set; } = new();
        public List<LoyaltyTransactionDto> RecentTransactions { get; set; } = [];
    }

    public sealed class LoyaltyCheckoutQuoteDto
    {
        public string LoyaltyTier { get; set; } = "Guest";
        public bool IsVip { get; set; }
        public string MembershipNumber { get; set; } = string.Empty;
        public int AvailablePoints { get; set; }
        public int RoomSubtotal { get; set; }
        public int OfferDiscountPercentage { get; set; }
        public int OfferDiscountAmount { get; set; }
        public int TierDiscountPercentage { get; set; }
        public int TierDiscountAmount { get; set; }
        public string AppliedDiscountSource { get; set; } = "None"; // Offer | LoyaltyTier | None
        public int AppliedDiscountPercentage { get; set; }
        public int AppliedDiscountAmount { get; set; }
        public int SubtotalAfterBestDiscount { get; set; }
        public int MaxRedeemablePoints { get; set; }
        public int MinRedeemPoints { get; set; }
        public decimal BdtPerPointRedeem { get; set; }
        public int PointsRedeemed { get; set; }
        public int PointsDiscountAmount { get; set; }
        public int FinalPayableTotal { get; set; }
        public int EstimatedPointsToEarn { get; set; }
    }

    public sealed class AdjustGuestLoyaltyRequestDto
    {
        public string? LoyaltyTier { get; set; }
        public int? PointsDelta { get; set; }
        public int? SetExactPoints { get; set; }
        public bool? IsVipOverride { get; set; }
        public string? VipNotes { get; set; }
        public string? Reason { get; set; }
    }
}
