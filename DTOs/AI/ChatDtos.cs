namespace Hotel_Management_System_Backend_dotNet.DTOs.AI;

public sealed class SendChatMessageRequest
{
    public Guid? ConversationId { get; set; }
    public string Message { get; set; } = string.Empty;
}

public sealed class ConfirmChatActionRequest
{
    public Guid ConversationId { get; set; }
    public Guid PendingActionId { get; set; }
    public bool Confirm { get; set; } = true;
}

public sealed class ChatLinkSuggestion
{
    public string Label { get; set; } = string.Empty;
    public string Href { get; set; } = string.Empty;
    public string Kind { get; set; } = "navigate"; // navigate | action
}

public sealed class ChatActionDetailItem
{
    public string Label { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
}

public sealed class ChatPendingActionDto
{
    public Guid Id { get; set; }
    public string ToolName { get; set; } = string.Empty;
    public string ActionTitle { get; set; } = string.Empty;
    public string ImpactSummary { get; set; } = string.Empty;
    public List<ChatActionDetailItem> Details { get; set; } = [];
    public bool IsDestructive { get; set; }
    public string Status { get; set; } = "Pending";
    public DateTime ExpiresAt { get; set; }
}

public sealed class ChatMessageDto
{
    public Guid Id { get; set; }
    public string Role { get; set; } = "assistant";
    public string Content { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public List<string> ToolsUsed { get; set; } = [];
    public List<ChatLinkSuggestion> Links { get; set; } = [];
    public List<string> QuickSuggestions { get; set; } = [];
    public ChatPendingActionDto? PendingAction { get; set; }
}

public sealed class ChatConversationSummaryDto
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string RoleContext { get; set; } = string.Empty;
    public DateTime UpdatedAt { get; set; }
    public int MessageCount { get; set; }
    public string? LastMessagePreview { get; set; }
}

public sealed class ChatConversationDetailDto
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string RoleContext { get; set; } = string.Empty;
    public DateTime UpdatedAt { get; set; }
    public List<ChatMessageDto> Messages { get; set; } = [];
    public ChatPendingActionDto? ActivePendingAction { get; set; }
}

public sealed class ChatCapabilitiesDto
{
    public bool IsAuthenticated { get; set; }
    public string DisplayName { get; set; } = "Guest Visitor";
    public string RoleLabel { get; set; } = "Visitor";
    public string? DepartmentScope { get; set; }
    public string ScopeSummary { get; set; } = string.Empty;
    public List<string> StarterPrompts { get; set; } = [];
    public List<string> AvailableCapabilities { get; set; } = [];
}

public sealed class ChatTurnResponseDto
{
    public Guid ConversationId { get; set; }
    public string ConversationTitle { get; set; } = string.Empty;
    public ChatMessageDto UserMessage { get; set; } = new();
    public ChatMessageDto AssistantMessage { get; set; } = new();
    public ChatPendingActionDto? ActivePendingAction { get; set; }
}
