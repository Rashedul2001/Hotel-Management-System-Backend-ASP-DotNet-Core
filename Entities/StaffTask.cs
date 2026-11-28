using System.ComponentModel.DataAnnotations;

namespace Hotel_Management_System_Backend_dotNet.Entities
{
    public class StaffTask
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Required]
        [MaxLength(200)]
        public string Title { get; set; } = string.Empty;

        [MaxLength(1000)]
        public string? Description { get; set; }

        [MaxLength(60)]
        public string Category { get; set; } = "General"; // FrontDesk | Housekeeping | Maintenance | Restaurant | Finance | General

        [MaxLength(30)]
        public string Priority { get; set; } = "Normal"; // Low | Normal | High | Urgent

        [MaxLength(30)]
        public string Status { get; set; } = "Pending"; // Pending | InProgress | Done | Cancelled

        [MaxLength(100)]
        public string? DepartmentId { get; set; }
        public Department? Department { get; set; }

        [Required]
        [MaxLength(100)]
        public string AssignedToUserId { get; set; } = string.Empty;
        public ApplicationUser? AssignedToUser { get; set; }

        [Required]
        [MaxLength(100)]
        public string AssignedByUserId { get; set; } = string.Empty;
        public ApplicationUser? AssignedByUser { get; set; }

        [MaxLength(60)]
        public string? LinkedEntityType { get; set; }

        [MaxLength(100)]
        public string? LinkedEntityId { get; set; }

        public DateTime? DueAt { get; set; }
        public DateTime? CompletedAt { get; set; }

        [MaxLength(500)]
        public string? CompletionNotes { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }
}
