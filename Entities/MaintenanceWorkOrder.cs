using System.ComponentModel.DataAnnotations;

namespace Hotel_Management_System_Backend_dotNet.Entities
{
    public class MaintenanceWorkOrder
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Required]
        [MaxLength(200)]
        public string Title { get; set; } = string.Empty;

        [Required]
        [MaxLength(150)]
        public string Location { get; set; } = string.Empty; // e.g. "Room 304", "2nd Floor Corridor"

        public Guid? RoomId { get; set; }
        public Room? Room { get; set; }

        [MaxLength(50)]
        public string Severity { get; set; } = "Medium"; // "Critical" | "High" | "Medium" | "Low"

        [MaxLength(50)]
        public string Status { get; set; } = "Open"; // "Open" | "InProgress" | "PendingParts" | "Resolved"

        [MaxLength(150)]
        public string AssignedTechnician { get; set; } = "Maintenance Staff";

        [MaxLength(100)]
        public string? AssignedUserId { get; set; }

        [MaxLength(100)]
        public string? AssignedByUserId { get; set; }

        public decimal? EstimatedCost { get; set; }

        public Guid? StaffTaskId { get; set; }

        [MaxLength(500)]
        public string? Description { get; set; }

        public DateTime ReportedAt { get; set; } = DateTime.UtcNow;
        public DateTime? ResolvedAt { get; set; }
    }
}
