namespace Hotel_Management_System_Backend_dotNet.DTOs.Knowledge;

public sealed class KnowledgeEntryDto
{
    public int Id { get; set; }
    public string EntryType { get; set; } = "Faq";
    public string Category { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public string? Summary { get; set; }
    public string Audience { get; set; } = "Public";
    public int DisplayOrder { get; set; }
    public bool IsPublished { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public sealed class UpsertKnowledgeEntryDto
{
    public string EntryType { get; set; } = "Faq";
    public string Category { get; set; } = "General";
    public string Title { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public string? Summary { get; set; }
    public string Audience { get; set; } = "Public";
    public int DisplayOrder { get; set; } = 0;
    public bool IsPublished { get; set; } = true;
}

public sealed class TogglePublishKnowledgeDto
{
    public bool IsPublished { get; set; }
}
