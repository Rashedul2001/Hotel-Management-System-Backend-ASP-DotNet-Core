using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.DTOs.AI;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Services.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Hotel_Management_System_Backend_dotNet.Services.AI;

public sealed record ChatStreamChunk(
    string EventType, // status | delta | complete | error
    object Payload
);

public interface IAIChatService
{
    Task<List<ChatConversationSummaryDto>> GetConversationsAsync(ChatCallerIdentity caller, CancellationToken ct = default);
    Task<ChatConversationDetailDto?> GetConversationAsync(Guid conversationId, ChatCallerIdentity caller, CancellationToken ct = default);
    Task<bool> DeleteConversationAsync(Guid conversationId, ChatCallerIdentity caller, CancellationToken ct = default);
    Task<int> DeleteAllConversationsAsync(ChatCallerIdentity caller, CancellationToken ct = default);
    Task<ChatTurnResponseDto> SendMessageAsync(SendChatMessageRequest request, ChatCallerIdentity caller, CancellationToken ct = default);
    IAsyncEnumerable<ChatStreamChunk> StreamMessageAsync(SendChatMessageRequest request, ChatCallerIdentity caller, CancellationToken ct = default);
    Task<ChatTurnResponseDto> ConfirmPendingActionAsync(ConfirmChatActionRequest request, ChatCallerIdentity caller, CancellationToken ct = default);
}

public sealed partial class AIChatService(
    ApplicationDbContext db,
    IChatCapabilityResolver capabilityResolver,
    IChatToolExecutor toolExecutor,
    IGeminiClient geminiClient,
    IOptions<GeminiSettings> settings) : IAIChatService
{
    private readonly ApplicationDbContext _db = db;
    private readonly IChatCapabilityResolver _capabilities = capabilityResolver;
    private readonly IChatToolExecutor _toolExecutor = toolExecutor;
    private readonly IGeminiClient _gemini = geminiClient;
    private readonly GeminiSettings _settings = settings.Value;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private static readonly IReadOnlyDictionary<Guid, ChatPendingAction> EmptyPendingActions =
        new Dictionary<Guid, ChatPendingAction>();

    private sealed class StoredMessageMetadata
    {
        public List<string> ToolsUsed { get; set; } = [];
        public List<ChatLinkSuggestion> Links { get; set; } = [];
        public List<string> QuickSuggestions { get; set; } = [];
        public Guid? PendingActionId { get; set; }
    }

    public async Task<List<ChatConversationSummaryDto>> GetConversationsAsync(ChatCallerIdentity caller, CancellationToken ct = default)
    {
        var query = FilterByCallerOwnership(_db.ChatConversations.AsNoTracking(), caller);
        var list = await query
            .OrderByDescending(c => c.UpdatedAt)
            .Take(30)
            .Select(c => new ChatConversationSummaryDto
            {
                Id = c.Id,
                Title = c.Title,
                RoleContext = c.RoleContext,
                UpdatedAt = c.UpdatedAt,
                MessageCount = c.Messages.Count,
                LastMessagePreview = c.Messages
                    .OrderByDescending(m => m.CreatedAt)
                    .Select(m => m.Content.Length > 90 ? m.Content.Substring(0, 90) + "..." : m.Content)
                    .FirstOrDefault()
            })
            .ToListAsync(ct);

        return list;
    }

    public async Task<ChatConversationDetailDto?> GetConversationAsync(Guid conversationId, ChatCallerIdentity caller, CancellationToken ct = default)
    {
        var conv = await FilterByCallerOwnership(_db.ChatConversations.AsNoTracking(), caller)
            .Include(c => c.Messages.OrderBy(m => m.CreatedAt))
            .Include(c => c.PendingActions)
            .FirstOrDefaultAsync(c => c.Id == conversationId, ct);

        if (conv is null) return null;

        var actionsById = conv.PendingActions.ToDictionary(a => a.Id);
        var activePending = conv.PendingActions
            .Where(a => a.Status == "Pending" && a.ExpiresAt > DateTime.UtcNow)
            .OrderByDescending(a => a.CreatedAt)
            .Select(MapPendingAction)
            .FirstOrDefault();

        return new ChatConversationDetailDto
        {
            Id = conv.Id,
            Title = conv.Title,
            RoleContext = conv.RoleContext,
            UpdatedAt = conv.UpdatedAt,
            ActivePendingAction = activePending,
            Messages = conv.Messages.OrderBy(m => m.CreatedAt).Select(m => MapMessage(m, actionsById)).ToList()
        };
    }

    public async Task<bool> DeleteConversationAsync(Guid conversationId, ChatCallerIdentity caller, CancellationToken ct = default)
    {
        var conv = await FilterByCallerOwnership(_db.ChatConversations, caller)
            .FirstOrDefaultAsync(c => c.Id == conversationId, ct);
        if (conv is null) return false;

        _db.ChatConversations.Remove(conv);
        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<int> DeleteAllConversationsAsync(ChatCallerIdentity caller, CancellationToken ct = default)
    {
        var convs = await FilterByCallerOwnership(_db.ChatConversations, caller).ToListAsync(ct);
        if (convs.Count == 0) return 0;

        _db.ChatConversations.RemoveRange(convs);
        await _db.SaveChangesAsync(ct);
        return convs.Count;
    }

    public async Task<ChatTurnResponseDto> SendMessageAsync(
        SendChatMessageRequest request,
        ChatCallerIdentity caller,
        CancellationToken ct = default)
    {
        ChatTurnResponseDto? final = null;
        await foreach (var chunk in StreamMessageAsync(request, caller, ct))
        {
            if (chunk.EventType == "complete" && chunk.Payload is ChatTurnResponseDto turn)
            {
                final = turn;
            }
            else if (chunk.EventType == "error")
            {
                throw new InvalidOperationException(chunk.Payload.ToString());
            }
        }
        return final ?? throw new InvalidOperationException("Chat processing did not complete.");
    }

    public async IAsyncEnumerable<ChatStreamChunk> StreamMessageAsync(
        SendChatMessageRequest request,
        ChatCallerIdentity caller,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        var userText = request.Message?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(userText))
        {
            yield return new ChatStreamChunk("error", new { message = "Message cannot be empty." });
            yield break;
        }

        yield return new ChatStreamChunk("status", new { text = "Understanding your request..." });

        var conversation = await ResolveOrCreateConversationAsync(request.ConversationId, userText, caller, ct);

        // Save user message immediately
        var userMsg = new ChatMessage
        {
            ConversationId = conversation.Id,
            Role = "user",
            Content = userText,
            CreatedAt = DateTime.UtcNow
        };
        _db.ChatMessages.Add(userMsg);
        conversation.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        // Check if conversation has an active Pending Action & user typed "confirm" / "cancel"
        var activePending = await _db.ChatPendingActions
            .Where(a => a.ConversationId == conversation.Id && a.Status == "Pending")
            .OrderByDescending(a => a.CreatedAt)
            .FirstOrDefaultAsync(ct);

        if (activePending is not null)
        {
            if (activePending.ExpiresAt <= DateTime.UtcNow)
            {
                activePending.Status = "Expired";
                activePending.ResolvedAt = DateTime.UtcNow;
                await _db.SaveChangesAsync(ct);
                activePending = null;
            }
            else if (IsConfirmUtterance(userText))
            {
                yield return new ChatStreamChunk("status", new { text = $"Executing: {activePending.ActionTitle}..." });
                var executedTurn = await ResolvePendingActionInternalAsync(conversation, activePending, confirm: true, userMsg, caller, ct);
                await foreach (var delta in EmitWordChunksAsync(executedTurn.AssistantMessage.Content, ct))
                    yield return delta;
                yield return new ChatStreamChunk("complete", executedTurn);
                yield break;
            }
            else if (IsCancelUtterance(userText))
            {
                var cancelledTurn = await ResolvePendingActionInternalAsync(conversation, activePending, confirm: false, userMsg, caller, ct);
                await foreach (var delta in EmitWordChunksAsync(cancelledTurn.AssistantMessage.Content, ct))
                    yield return delta;
                yield return new ChatStreamChunk("complete", cancelledTurn);
                yield break;
            }
            else
            {
                // User pivoted to a new topic/modification — supersede stale pending action cleanly
                activePending.Status = "Cancelled";
                activePending.ResultMessage = "Superseded by follow-up message.";
                activePending.ResolvedAt = DateTime.UtcNow;
                await _db.SaveChangesAsync(ct);
            }
        }

        // Prepare role-filtered tools & system prompt
        var allowedTools = _capabilities.GetAllowedTools(caller);
        var allowedToolNames = allowedTools.Select(t => t.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var systemPrompt = _capabilities.BuildSystemPrompt(caller, allowedTools);

        var functionDeclarations = allowedTools.Select(t => (object)new
        {
            name = t.Name,
            description = t.Description,
            parameters = t.ParametersSchema
        }).ToList();

        // Build Gemini contents from recent PostgreSQL history
        var historyLimit = Math.Max(4, _settings.HistoryTurnLimit);
        var recentMessages = await _db.ChatMessages
            .AsNoTracking()
            .Where(m => m.ConversationId == conversation.Id)
            .OrderByDescending(m => m.CreatedAt)
            .Take(historyLimit)
            .OrderBy(m => m.CreatedAt)
            .ToListAsync(ct);

        var geminiContents = recentMessages.Select(m =>
            JsonSerializer.SerializeToElement(new
            {
                role = m.Role == "assistant" ? "model" : "user",
                parts = new[] { new { text = m.Content } }
            }, JsonOptions)).ToList();

        var toolsUsed = new List<string>();
        var collectedLinks = new List<ChatLinkSuggestion>();
        ChatPendingAction? stagedPendingAction = null;
        string finalAssistantText = string.Empty;
        string? fatalError = null;

        var maxLoops = Math.Clamp(_settings.MaxToolLoops, 2, 10);
        for (int step = 0; step < maxLoops; step++)
        {
            var turn = await _gemini.GenerateWithToolsAsync(systemPrompt, geminiContents, functionDeclarations, ct);
            if (!turn.Succeeded)
            {
                fatalError = turn.ErrorMessage ?? "Unable to reach the AI assistant right now.";
                break;
            }

            if (turn.FunctionCalls.Count == 0)
            {
                finalAssistantText = turn.TextResponse;
                break;
            }

            // Append exact raw model turn (preserving thoughtSignature!)
            if (turn.RawModelContent.HasValue)
            {
                geminiContents.Add(turn.RawModelContent.Value);
            }

            var functionResponseParts = new List<object>();

            foreach (var fc in turn.FunctionCalls)
            {
                toolsUsed.Add(fc.Name);
                yield return new ChatStreamChunk("status", new { text = FormatToolStatusMessage(fc.Name) });

                var toolResult = await _toolExecutor.InvokeOrStageAsync(fc.Name, fc.Args, caller, allowedToolNames, ct);
                if (toolResult.Links.Count > 0)
                {
                    collectedLinks.AddRange(toolResult.Links);
                }

                if (toolResult.StagedDraft is { } draft)
                {
                    var ttl = Math.Max(5, _settings.PendingActionTtlMinutes);
                    var pendingEntity = new ChatPendingAction
                    {
                        ConversationId = conversation.Id,
                        OwnerUserId = caller.UserId,
                        OwnerVisitorSessionId = caller.VisitorSessionId,
                        ToolName = fc.Name,
                        ArgumentsJson = fc.Args.GetRawText(),
                        ActionTitle = draft.ActionTitle,
                        ImpactSummary = draft.ImpactSummary,
                        DetailsJson = JsonSerializer.Serialize(draft.Details, JsonOptions),
                        IsDestructive = draft.IsDestructive,
                        Status = "Pending",
                        CreatedAt = DateTime.UtcNow,
                        ExpiresAt = DateTime.UtcNow.AddMinutes(ttl)
                    };
                    _db.ChatPendingActions.Add(pendingEntity);
                    await _db.SaveChangesAsync(ct);
                    stagedPendingAction = pendingEntity;

                    functionResponseParts.Add(new
                    {
                        functionResponse = new
                        {
                            name = fc.Name,
                            response = new
                            {
                                status = "PENDING_CONFIRMATION",
                                actionTitle = draft.ActionTitle,
                                impactSummary = draft.ImpactSummary,
                                details = draft.Details,
                                instruction = "Summarize what will happen and ask the user to click Confirm or reply 'confirm' to execute (or 'cancel' to abort)."
                            }
                        }
                    });
                }
                else
                {
                    functionResponseParts.Add(new
                    {
                        functionResponse = new
                        {
                            name = fc.Name,
                            response = toolResult.Ok
                                ? new { ok = true, result = toolResult.Payload }
                                : (object)new { ok = false, error = toolResult.ErrorMessage ?? "Tool execution failed." }
                        }
                    });
                }
            }

            geminiContents.Add(JsonSerializer.SerializeToElement(new
            {
                role = "user",
                parts = functionResponseParts
            }, JsonOptions));

            if (step == maxLoops - 1)
            {
                finalAssistantText = string.IsNullOrWhiteSpace(turn.TextResponse)
                    ? "I gathered the latest details from Hotel Velora. Please review the summary above or ask a follow-up question."
                    : turn.TextResponse;
            }
        }

        if (fatalError is not null)
        {
            finalAssistantText = $"I ran into a temporary AI service issue: {fatalError}. Please try again shortly.";
        }
        else if (string.IsNullOrWhiteSpace(finalAssistantText))
        {
            finalAssistantText = stagedPendingAction is not null
                ? $"Please confirm if you'd like me to proceed with **{stagedPendingAction.ActionTitle}**: {stagedPendingAction.ImpactSummary}"
                : "I checked your request, let me know how you'd like to proceed!";
        }

        var distinctLinks = collectedLinks
            .GroupBy(l => l.Href, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .Take(4)
            .ToList();

        var quickSuggestions = BuildQuickSuggestions(caller, stagedPendingAction is not null);
        var metadata = new StoredMessageMetadata
        {
            ToolsUsed = toolsUsed.Distinct().ToList(),
            Links = distinctLinks,
            QuickSuggestions = quickSuggestions,
            PendingActionId = stagedPendingAction?.Id
        };

        var assistantMsg = new ChatMessage
        {
            ConversationId = conversation.Id,
            Role = "assistant",
            Content = finalAssistantText,
            MetadataJson = JsonSerializer.Serialize(metadata, JsonOptions),
            CreatedAt = DateTime.UtcNow
        };
        _db.ChatMessages.Add(assistantMsg);
        conversation.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        await foreach (var delta in EmitWordChunksAsync(finalAssistantText, ct))
        {
            yield return delta;
        }

        var pendingDto = stagedPendingAction is not null ? MapPendingAction(stagedPendingAction) : null;
        var responseDto = new ChatTurnResponseDto
        {
            ConversationId = conversation.Id,
            ConversationTitle = conversation.Title,
            UserMessage = MapMessage(userMsg, EmptyPendingActions),
            AssistantMessage = new ChatMessageDto
            {
                Id = assistantMsg.Id,
                Role = "assistant",
                Content = assistantMsg.Content,
                CreatedAt = assistantMsg.CreatedAt,
                ToolsUsed = metadata.ToolsUsed,
                Links = metadata.Links,
                QuickSuggestions = metadata.QuickSuggestions,
                PendingAction = pendingDto
            },
            ActivePendingAction = pendingDto
        };

        yield return new ChatStreamChunk("complete", responseDto);
    }

    public async Task<ChatTurnResponseDto> ConfirmPendingActionAsync(
        ConfirmChatActionRequest request,
        ChatCallerIdentity caller,
        CancellationToken ct = default)
    {
        var conversation = await FilterByCallerOwnership(_db.ChatConversations, caller)
            .FirstOrDefaultAsync(c => c.Id == request.ConversationId, ct)
            ?? throw new KeyNotFoundException("Conversation not found.");

        var pending = await _db.ChatPendingActions
            .FirstOrDefaultAsync(a => a.Id == request.PendingActionId && a.ConversationId == conversation.Id, ct)
            ?? throw new KeyNotFoundException("Pending action not found.");

        if (pending.Status != "Pending")
        {
            throw new InvalidOperationException($"This action is already {pending.Status}.");
        }

        if (pending.ExpiresAt <= DateTime.UtcNow)
        {
            pending.Status = "Expired";
            pending.ResolvedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);
            throw new InvalidOperationException("Confirmation window expired. Please request the action again.");
        }

        var syntheticUserMsg = new ChatMessage
        {
            ConversationId = conversation.Id,
            Role = "user",
            Content = request.Confirm ? $"Confirmed: {pending.ActionTitle}" : $"Cancelled: {pending.ActionTitle}",
            CreatedAt = DateTime.UtcNow
        };
        _db.ChatMessages.Add(syntheticUserMsg);
        await _db.SaveChangesAsync(ct);

        return await ResolvePendingActionInternalAsync(conversation, pending, request.Confirm, syntheticUserMsg, caller, ct);
    }

    // -------------------------------------------------------------------------
    // INTERNAL HELPERS
    // -------------------------------------------------------------------------

    private async Task<ChatTurnResponseDto> ResolvePendingActionInternalAsync(
        ChatConversation conversation,
        ChatPendingAction pending,
        bool confirm,
        ChatMessage userMsg,
        ChatCallerIdentity caller,
        CancellationToken ct)
    {
        string content;
        var links = new List<ChatLinkSuggestion>();
        var toolsUsed = new List<string> { pending.ToolName };

        if (!confirm)
        {
            pending.Status = "Cancelled";
            pending.ResultMessage = "Cancelled by user.";
            pending.ResolvedAt = DateTime.UtcNow;
            content = $"Cancelled **{pending.ActionTitle}**. No changes were made.";
        }
        else
        {
            var allowedTools = _capabilities.GetAllowedTools(caller)
                .Select(t => t.Name)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var outcome = await _toolExecutor.ExecuteConfirmedAsync(pending, caller, allowedTools, ct);
            pending.ResolvedAt = DateTime.UtcNow;

            if (outcome.Ok)
            {
                pending.Status = "Executed";
                links = outcome.Links;
                var msgExtract = ExtractMessageProperty(outcome.Payload) ?? $"{pending.ActionTitle} completed successfully.";
                pending.ResultMessage = msgExtract;
                content = $"Done — **{pending.ActionTitle}** has been executed.\n\n{msgExtract}";
            }
            else
            {
                pending.Status = "Failed";
                pending.ResultMessage = outcome.ErrorMessage ?? "Execution failed.";
                content = $"Could not complete **{pending.ActionTitle}**: {pending.ResultMessage}";
            }
        }

        var metadata = new StoredMessageMetadata
        {
            ToolsUsed = toolsUsed,
            Links = links,
            QuickSuggestions = BuildQuickSuggestions(caller, hasPending: false),
            PendingActionId = pending.Id
        };

        var assistantMsg = new ChatMessage
        {
            ConversationId = conversation.Id,
            Role = "assistant",
            Content = content,
            MetadataJson = JsonSerializer.Serialize(metadata, JsonOptions),
            CreatedAt = DateTime.UtcNow
        };
        _db.ChatMessages.Add(assistantMsg);
        conversation.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        return new ChatTurnResponseDto
        {
            ConversationId = conversation.Id,
            ConversationTitle = conversation.Title,
            UserMessage = MapMessage(userMsg, EmptyPendingActions),
            AssistantMessage = MapMessage(assistantMsg, new Dictionary<Guid, ChatPendingAction> { [pending.Id] = pending }),
            ActivePendingAction = null
        };
    }

    private async Task<ChatConversation> ResolveOrCreateConversationAsync(
        Guid? requestedId,
        string firstPrompt,
        ChatCallerIdentity caller,
        CancellationToken ct)
    {
        if (requestedId.HasValue)
        {
            var existing = await FilterByCallerOwnership(_db.ChatConversations, caller)
                .FirstOrDefaultAsync(c => c.Id == requestedId.Value, ct);
            if (existing is not null)
            {
                existing.RoleContext = caller.RoleContextKey;
                return existing;
            }
        }

        var title = firstPrompt.Length > 48 ? firstPrompt[..45].TrimEnd() + "..." : firstPrompt;
        var conv = new ChatConversation
        {
            UserId = caller.UserId,
            VisitorSessionId = caller.UserId is null ? caller.VisitorSessionId : null,
            RoleContext = caller.RoleContextKey,
            Title = title,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        _db.ChatConversations.Add(conv);
        await _db.SaveChangesAsync(ct);
        return conv;
    }

    private static IQueryable<ChatConversation> FilterByCallerOwnership(
        IQueryable<ChatConversation> query,
        ChatCallerIdentity caller)
    {
        if (caller.IsAuthenticated && !string.IsNullOrWhiteSpace(caller.UserId))
        {
            return query.Where(c => c.UserId == caller.UserId);
        }

        if (!string.IsNullOrWhiteSpace(caller.VisitorSessionId))
        {
            return query.Where(c => c.UserId == null && c.VisitorSessionId == caller.VisitorSessionId);
        }

        return query.Where(_ => false);
    }

    private static ChatMessageDto MapMessage(
        ChatMessage m,
        IReadOnlyDictionary<Guid, ChatPendingAction> actionsById)
    {
        StoredMessageMetadata? meta = null;
        if (!string.IsNullOrWhiteSpace(m.MetadataJson))
        {
            try
            {
                meta = JsonSerializer.Deserialize<StoredMessageMetadata>(m.MetadataJson, JsonOptions);
            }
            catch
            {
                // Ignore corrupt metadata
            }
        }

        ChatPendingActionDto? pendingDto = null;
        if (meta?.PendingActionId is Guid pid && actionsById.TryGetValue(pid, out var pa))
        {
            pendingDto = MapPendingAction(pa);
        }

        return new ChatMessageDto
        {
            Id = m.Id,
            Role = m.Role,
            Content = m.Content,
            CreatedAt = m.CreatedAt,
            ToolsUsed = meta?.ToolsUsed ?? [],
            Links = meta?.Links ?? [],
            QuickSuggestions = meta?.QuickSuggestions ?? [],
            PendingAction = pendingDto
        };
    }

    private static ChatPendingActionDto MapPendingAction(ChatPendingAction pa)
    {
        List<ChatActionDetailItem> details = [];
        try
        {
            details = JsonSerializer.Deserialize<List<ChatActionDetailItem>>(pa.DetailsJson, JsonOptions) ?? [];
        }
        catch
        {
            // Ignore malformed details JSON
        }

        return new ChatPendingActionDto
        {
            Id = pa.Id,
            ToolName = pa.ToolName,
            ActionTitle = pa.ActionTitle,
            ImpactSummary = pa.ImpactSummary,
            Details = details,
            IsDestructive = pa.IsDestructive,
            Status = pa.Status,
            ExpiresAt = pa.ExpiresAt
        };
    }

    private static async IAsyncEnumerable<ChatStreamChunk> EmitWordChunksAsync(
        string text,
        [EnumeratorCancellation] CancellationToken ct)
    {
        if (string.IsNullOrEmpty(text)) yield break;

        const int chunkSize = 28;
        for (int i = 0; i < text.Length; i += chunkSize)
        {
            ct.ThrowIfCancellationRequested();
            var slice = text.Substring(i, Math.Min(chunkSize, text.Length - i));
            yield return new ChatStreamChunk("delta", new { text = slice });
            await Task.Delay(12, ct);
        }
    }

    private static string? ExtractMessageProperty(object? payload)
    {
        if (payload is null) return null;
        try
        {
            var json = JsonSerializer.SerializeToElement(payload, JsonOptions);
            if (json.TryGetProperty("message", out var msg) && msg.ValueKind == JsonValueKind.String)
                return msg.GetString();
        }
        catch
        {
            // Ignore serialization issues
        }
        return null;
    }

    private static List<string> BuildQuickSuggestions(ChatCallerIdentity caller, bool hasPending)
    {
        if (hasPending) return ["confirm", "cancel"];
        if (!caller.IsAuthenticated) return ["Show available rooms", "Check cancellation policy", "View current offers"];
        if (!caller.IsPmsUser) return ["Show my bookings", "Check my loyalty points", "View in-room dining menu"];
        return [];
    }

    private static string FormatToolStatusMessage(string toolName) => toolName switch
    {
        ChatToolNames.SearchRoomsAndAvailability => "Checking live room availability...",
        ChatToolNames.SearchHotelKnowledge => "Searching hotel policies & FAQs...",
        ChatToolNames.GetHotelInfoAndContacts => "Loading hotel details & contacts...",
        ChatToolNames.GetDiningMenuAndOffers => "Fetching dining menu & active offers...",
        ChatToolNames.GetMyBookingsAndFolio => "Checking your reservations & folio...",
        ChatToolNames.GetMyLoyaltyAndProfile => "Loading your loyalty & stay status...",
        ChatToolNames.GetMyStaffTasksAndHr => "Checking your assigned tasks & HR profile...",
        ChatToolNames.GetFrontDeskOperations => "Fetching Front Desk arrivals & departures...",
        ChatToolNames.GetGuestBillingAndFolios => "Checking guest folios & balances...",
        ChatToolNames.GetHousekeepingOverview => "Checking room cleanliness & housekeeping tasks...",
        ChatToolNames.GetMaintenanceWorkOrders => "Loading maintenance work orders...",
        ChatToolNames.GetRestaurantOrdersAndMenu => "Fetching kitchen & room-service queue...",
        ChatToolNames.GetDepartmentInventory => "Checking department inventory levels...",
        ChatToolNames.GetFinanceAndReportsSummary => "Calculating financial ledger & payroll metrics...",
        ChatToolNames.GetExecutiveDashboard => "Loading executive KPIs...",
        _ => "Reviewing action details..."
    };

    private static bool IsConfirmUtterance(string input) =>
        ConfirmRegex().IsMatch(input.Trim());

    private static bool IsCancelUtterance(string input) =>
        CancelRegex().IsMatch(input.Trim());

    [GeneratedRegex(@"^(yes|y|confirm|confirmed|yes,?\s*confirm|proceed|go\s*ahead|do\s*it|approve|approved|ok|okay)\.?$", RegexOptions.IgnoreCase)]
    private static partial Regex ConfirmRegex();

    [GeneratedRegex(@"^(no|n|cancel|abort|stop|reject|never\s*mind|don'?t)\.?$", RegexOptions.IgnoreCase)]
    private static partial Regex CancelRegex();
}
