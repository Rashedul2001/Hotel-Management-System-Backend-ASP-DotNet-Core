namespace Hotel_Management_System_Backend_dotNet.Entities
{
    public class Offer
    {
        public int Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Discount { get; set; } = string.Empty;
        public string? Code { get; set; }
        public int? DiscountPercentage { get; set; }
        public Guid? RoomId { get; set; }
        public Room? Room { get; set; }
        public string? Category { get; set; }
        public string ImageUrl { get; set; } = string.Empty;
        public string? ImagePublicId { get; set; }
        public bool IsActive { get; set; } = true;
        public DateTime? StartDate { get; set; }
        public DateTime? ValidUntil { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
