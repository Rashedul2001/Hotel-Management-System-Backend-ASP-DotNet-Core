using System.ComponentModel.DataAnnotations;

namespace Hotel_Management_System_Backend_dotNet.Entities
{
    public class LostAndFoundItem
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Required]
        [MaxLength(180)]
        public string ItemName { get; set; } = string.Empty;

        [MaxLength(800)]
        public string? Description { get; set; }

        [Required]
        [MaxLength(150)]
        public string LocationFound { get; set; } = string.Empty;

        public Guid? RoomId { get; set; }
        public Room? Room { get; set; }

        [MaxLength(150)]
        public string FoundByName { get; set; } = string.Empty;

        [MaxLength(100)]
        public string? FoundByUserId { get; set; }

        public DateTime DateFound { get; set; } = DateTime.UtcNow;

        [MaxLength(40)]
        public string Status { get; set; } = "Stored"; // Stored | Claimed | Disposed

        [MaxLength(150)]
        public string? ClaimedByGuestName { get; set; }

        [MaxLength(150)]
        public string? ClaimedByContact { get; set; }

        public DateTime? ClaimedAt { get; set; }

        [MaxLength(500)]
        public string? Notes { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }
}
