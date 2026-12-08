namespace Hotel_Management_System_Backend_dotNet.DTOs.Profile
{
    public sealed class ProfileResponseDto
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? PreferredName { get; set; }
        public string Email { get; set; } = string.Empty;
        public bool EmailVerified { get; set; }
        public string? PhoneNumber { get; set; }
        public bool PhoneVerified { get; set; }
        public string? NationalId { get; set; }
        public string? PassportNumber { get; set; }
        public string? DateOfBirth { get; set; }
        public string? Address { get; set; }
        public string? City { get; set; }
        public string? Country { get; set; }
        public string? PostalCode { get; set; }
        public string? About { get; set; }
        public string? ProfileImageUrl { get; set; }
        public string? MemberSince { get; set; }

        public bool TwoFactorEnabled { get; set; }
        public bool HasPassword { get; set; } = true;
        public string? LastPasswordChange { get; set; }
        public string? LastLoginAt { get; set; }

        public string? PreferredRoomType { get; set; }
        public string? PreferredBedType { get; set; }
        public string? PreferredFloor { get; set; }
        public string? SmokingPreference { get; set; }
        public string? AccessibilityNeeds { get; set; }
        public List<string> FavoriteRoomIds { get; set; } = [];

        public string? MembershipNumber { get; set; }
        public string LoyaltyTier { get; set; } = "Guest";
        public int LoyaltyPoints { get; set; }
        public int LifetimePoints { get; set; }
        public bool IsVip { get; set; }
        public bool IsVipOverride { get; set; }
        public string? VipNotes { get; set; }

        public NotificationPreferencesDto NotificationPreferences { get; set; } = new();
        public ConnectedAccountsDto ConnectedAccounts { get; set; } = new();

        public List<GuestBookingProfileDto> Bookings { get; set; } = [];
        public List<object> Activities { get; set; } = [];
        public int ReviewCount { get; set; }
        public int AccountCount { get; set; } = 1;
    }

    public sealed class GuestBookingProfileDto
    {
        public string Id { get; set; } = string.Empty;
        public string HotelName { get; set; } = "Velora Hotels & Suites";
        public string RoomName { get; set; } = string.Empty;
        public string CheckIn { get; set; } = string.Empty;
        public string CheckOut { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public int Amount { get; set; }
        public string Currency { get; set; } = "৳";
    }

    public sealed class NotificationPreferencesDto
    {
        public bool EmailNotificationsEnabled { get; set; } = true;
        public bool PushNotificationsEnabled { get; set; } = true;
        public bool BookingUpdates { get; set; } = true;
        public bool PromotionalOffers { get; set; } = true;
        public bool ReviewReminders { get; set; } = true;
        public bool SecurityAlerts { get; set; } = true;
    }
}
