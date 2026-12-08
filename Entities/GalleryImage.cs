namespace Hotel_Management_System_Backend_dotNet.Entities
{
    public class GalleryImage
    {
        public int Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Category { get; set; } = "Rooms"; // Rooms, Dining, Wellness, Exterior, Experiences
        public string? Description { get; set; }
        public string ImageUrl { get; set; } = string.Empty;
        public string? PublicId { get; set; }
        public bool Featured { get; set; } = false;
        public int DisplayOrder { get; set; } = 0;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
