namespace Hotel_Management_System_Backend_dotNet.Entities
{
    public class Notification
    {
        public int Id { get; set; }
        public string? UserId { get; set; } // Specific user/guest id if targeted
        public string TargetRole { get; set; } = "Staff"; // "Staff", "Guest", "All"
        public string Title { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public string Type { get; set; } = "system"; // contact, booking, payment, warning, system
        public string? Link { get; set; }
        public bool IsRead { get; set; } = false;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
