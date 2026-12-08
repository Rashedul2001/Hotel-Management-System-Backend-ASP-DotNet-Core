namespace Hotel_Management_System_Backend_dotNet.Entities;

public class ChatConversation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string? UserId { get; set; }
    public ApplicationUser? User { get; set; }
    public string? VisitorSessionId { get; set; }
    public string RoleContext { get; set; } = "Visitor";
    public string Title { get; set; } = "New Conversation";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<ChatMessage> Messages { get; set; } = new List<ChatMessage>();
    public ICollection<ChatPendingAction> PendingActions { get; set; } = new List<ChatPendingAction>();
}

public class ChatMessage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ConversationId { get; set; }
    public ChatConversation? Conversation { get; set; }
    public string Role { get; set; } = "user"; // user | assistant
    public string Content { get; set; } = string.Empty;
    public string? MetadataJson { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class ChatPendingAction
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ConversationId { get; set; }
    public ChatConversation? Conversation { get; set; }
    public string? OwnerUserId { get; set; }
    public string? OwnerVisitorSessionId { get; set; }
    public string ToolName { get; set; } = string.Empty;
    public string ArgumentsJson { get; set; } = "{}";
    public string ActionTitle { get; set; } = string.Empty;
    public string ImpactSummary { get; set; } = string.Empty;
    public string DetailsJson { get; set; } = "[]";
    public bool IsDestructive { get; set; } = false;
    public string Status { get; set; } = "Pending"; // Pending | Executed | Cancelled | Expired | Failed
    public string? ResultMessage { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAt { get; set; } = DateTime.UtcNow.AddMinutes(15);
    public DateTime? ResolvedAt { get; set; }
}
