namespace Hotel_Management_System_Backend_dotNet.Entities;

public class HotelKnowledgeEntry
{
    public int Id { get; set; }
    public string EntryType { get; set; } = "Faq"; // Faq | Terms | Privacy | Policy
    public string Category { get; set; } = "General";
    public string Title { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public string? Summary { get; set; }
    public string Audience { get; set; } = "Public"; // Public | Staff
    public int DisplayOrder { get; set; } = 0;
    public bool IsPublished { get; set; } = true;
    public string? UpdatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
