using System.ComponentModel.DataAnnotations;

namespace Hotel_Management_System_Backend_dotNet.DTOs.Profile
{
    public sealed class UpdateProfileRequestDto
    {
        [Required(ErrorMessage = "Full name is required.")]
        [MaxLength(100, ErrorMessage = "Full name cannot exceed 100 characters.")]
        public string Name { get; set; } = string.Empty;

        [MaxLength(100, ErrorMessage = "Preferred name cannot exceed 100 characters.")]
        public string? PreferredName { get; set; }

        [MaxLength(30, ErrorMessage = "Phone number cannot exceed 30 characters.")]
        public string? PhoneNumber { get; set; }

        [MaxLength(50, ErrorMessage = "National ID cannot exceed 50 characters.")]
        public string? NationalId { get; set; }

        [MaxLength(50, ErrorMessage = "Passport number cannot exceed 50 characters.")]
        public string? PassportNumber { get; set; }

        public string? DateOfBirth { get; set; }

        [MaxLength(255, ErrorMessage = "Address cannot exceed 255 characters.")]
        public string? Address { get; set; }

        [MaxLength(100, ErrorMessage = "City cannot exceed 100 characters.")]
        public string? City { get; set; }

        [MaxLength(100, ErrorMessage = "Country cannot exceed 100 characters.")]
        public string? Country { get; set; }

        [MaxLength(20, ErrorMessage = "Postal code cannot exceed 20 characters.")]
        public string? PostalCode { get; set; }

        [MaxLength(1000, ErrorMessage = "About text cannot exceed 1000 characters.")]
        public string? About { get; set; }

        [MaxLength(50)]
        public string? PreferredRoomType { get; set; }

        [MaxLength(50)]
        public string? PreferredBedType { get; set; }

        [MaxLength(50)]
        public string? PreferredFloor { get; set; }

        [MaxLength(50)]
        public string? SmokingPreference { get; set; }

        [MaxLength(500, ErrorMessage = "Accessibility needs cannot exceed 500 characters.")]
        public string? AccessibilityNeeds { get; set; }

        public List<string>? FavoriteRoomIds { get; set; }
    }
}
