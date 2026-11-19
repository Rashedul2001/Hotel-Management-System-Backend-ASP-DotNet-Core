namespace Hotel_Management_System_Backend_dotNet.Entities
{
    public enum ContactStatus
    {
        Pending = 0,
        Replied = 1,
        Archived = 2
    }

    public class ContactMessage
    {
        public int Id { get; set; }
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string? Phone { get; set; }
        public string Subject { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public string InquiryType { get; set; } = "general"; // general, reservation, events
        public ContactStatus Status { get; set; } = ContactStatus.Pending;
        public string? ReplyMessage { get; set; }
        public DateTime? RepliedAt { get; set; }
        public string? RepliedBy { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
