namespace Hotel_Management_System_Backend_dotNet.Entities
{
    public class RoomType
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }
        public int BasePrice { get; set; }
        public int DefaultCapacity { get; set; } = 2;
        public string? ImageUrl { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
