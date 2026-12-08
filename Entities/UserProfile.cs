using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Hotel_Management_System_Backend_dotNet.Entities
{
    public class UserProfile
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Required]
        [ForeignKey(nameof(User))]
        public string UserId { get; set; } = string.Empty;

        public ApplicationUser User { get; set; } = null!;

        [MaxLength(100)]
        public string? PreferredName { get; set; }

        [MaxLength(50)]
        public string? NationalId { get; set; }

        [MaxLength(50)]
        public string? PassportNumber { get; set; }

        public DateOnly? DateOfBirth { get; set; }

        [MaxLength(255)]
        public string? Address { get; set; }

        [MaxLength(100)]
        public string? City { get; set; }

        [MaxLength(100)]
        public string? Country { get; set; }

        [MaxLength(20)]
        public string? PostalCode { get; set; }

        [MaxLength(1000)]
        public string? About { get; set; }

        // Stay Preferences
        [MaxLength(50)]
        public string? PreferredRoomType { get; set; }

        [MaxLength(50)]
        public string? PreferredBedType { get; set; }

        [MaxLength(50)]
        public string? PreferredFloor { get; set; }

        [MaxLength(50)]
        public string? SmokingPreference { get; set; }

        [MaxLength(500)]
        public string? AccessibilityNeeds { get; set; }

        // Loved / Favorite Rooms (Stored as serialized JSON array of Room IDs)
        [Column(TypeName = "text")]
        public string? FavoriteRoomIds { get; set; }

        public List<string> GetFavoriteRoomIds()
        {
            if (string.IsNullOrWhiteSpace(FavoriteRoomIds))
                return [];
            try
            {
                return System.Text.Json.JsonSerializer.Deserialize<List<string>>(FavoriteRoomIds) ?? [];
            }
            catch
            {
                return [];
            }
        }

        public void SetFavoriteRoomIds(IEnumerable<string> ids)
        {
            var cleaned = ids
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Select(id => id.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            FavoriteRoomIds = System.Text.Json.JsonSerializer.Serialize(cleaned);
        }

        // Loyalty Details
        [MaxLength(30)]
        public string? MembershipNumber { get; set; }

        [MaxLength(50)]
        public string LoyaltyTier { get; set; } = "Guest";

        public int LoyaltyPoints { get; set; } = 0;

        public int LifetimePoints { get; set; } = 0;

        public bool IsVipOverride { get; set; } = false;

        [MaxLength(500)]
        public string? VipNotes { get; set; }

        public DateTime? TierUpdatedAt { get; set; }

        // Notification & Communication Preferences
        public bool EmailNotificationsEnabled { get; set; } = true;

        public bool PushNotificationsEnabled { get; set; } = true;

        public bool BookingUpdatesEnabled { get; set; } = true;

        public bool PromotionalOffersEnabled { get; set; } = true;

        public bool ReviewRemindersEnabled { get; set; } = true;

        public bool SecurityAlertsEnabled { get; set; } = true;

        // Security / Audit Timestamps
        public DateTime? LastPasswordChange { get; set; }

        public DateTime? LastLoginAt { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }
}
