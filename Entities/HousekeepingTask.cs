using System.ComponentModel.DataAnnotations;

namespace Hotel_Management_System_Backend_dotNet.Entities
{
    public class HousekeepingTask
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid();

        public Guid RoomId { get; set; }
        public Room? Room { get; set; }

        public int RoomNumber { get; set; }

        [MaxLength(100)]
        public string RoomCategory { get; set; } = "Deluxe Room";

        [MaxLength(50)]
        public string Priority { get; set; } = "Normal"; // "Urgent" | "High" | "Normal"

        [MaxLength(50)]
        public string Status { get; set; } = "Pending"; // "Pending" | "InProgress" | "Inspection" | "Clean"

        [MaxLength(150)]
        public string AssignedAttendant { get; set; } = "Housekeeping Staff";

        [MaxLength(100)]
        public string? AssignedUserId { get; set; }

        [MaxLength(100)]
        public string? AssignedByUserId { get; set; }

        [MaxLength(500)]
        public string? Notes { get; set; }

        public Guid? StaffTaskId { get; set; }

        [MaxLength(50)]
        public string DueTime { get; set; } = "14:00";

        public bool IsOverdue { get; set; } = false;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? CompletedAt { get; set; }
    }
}
