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

        // Loyalty Details
        [MaxLength(50)]
        public string LoyaltyTier { get; set; } = "Guest";

        public int LoyaltyPoints { get; set; } = 0;

        // Security / Audit Timestamps
        public DateTime? LastPasswordChange { get; set; }

        public DateTime? LastLoginAt { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }
}
