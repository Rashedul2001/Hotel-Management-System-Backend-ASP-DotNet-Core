using System.Text.Json;
using Hotel_Management_System_Backend_dotNet.DTOs.AI;
using Hotel_Management_System_Backend_dotNet.Services.AI;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Hotel_Management_System_Backend_dotNet.Controllers;

[Route("api/chat")]
[ApiController]
[AllowAnonymous]
public class ChatController(
    IChatCapabilityResolver capabilityResolver,
    IAIChatService aiChatService) : ControllerBase
{
    private const string VisitorCookieName = "Velora.ChatVisitor";
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly IChatCapabilityResolver _capabilities = capabilityResolver;
    private readonly IAIChatService _chat = aiChatService;

    [HttpGet("capabilities")]
    public async Task<ActionResult<ChatCapabilitiesDto>> GetCapabilities(CancellationToken ct)
    {
        var caller = await ResolveCallerWithVisitorCookieAsync(createIfMissing: true, ct);
        return Ok(_capabilities.BuildCapabilitiesDto(caller));
    }

    [HttpGet("conversations")]
    public async Task<ActionResult<List<ChatConversationSummaryDto>>> GetConversations(CancellationToken ct)
    {
        var caller = await ResolveCallerWithVisitorCookieAsync(createIfMissing: true, ct);
        return Ok(await _chat.GetConversationsAsync(caller, ct));
    }

    [HttpGet("conversations/{id:guid}")]
    public async Task<ActionResult<ChatConversationDetailDto>> GetConversation(Guid id, CancellationToken ct)
    {
        var caller = await ResolveCallerWithVisitorCookieAsync(createIfMissing: false, ct);
        var conv = await _chat.GetConversationAsync(id, caller, ct);
        if (conv is null) return NotFound(new { message = "Conversation not found." });
        return Ok(conv);
    }

    [HttpDelete("conversations/{id:guid}")]
    public async Task<IActionResult> DeleteConversation(Guid id, CancellationToken ct)
    {
        var caller = await ResolveCallerWithVisitorCookieAsync(createIfMissing: false, ct);
        var deleted = await _chat.DeleteConversationAsync(id, caller, ct);
        if (!deleted) return NotFound(new { message = "Conversation not found." });
        return Ok(new { message = "Conversation deleted." });
    }

    [HttpDelete("conversations")]
    public async Task<IActionResult> DeleteAllConversations(CancellationToken ct)
    {
        var caller = await ResolveCallerWithVisitorCookieAsync(createIfMissing: false, ct);
        var count = await _chat.DeleteAllConversationsAsync(caller, ct);
        return Ok(new { deletedCount = count, message = "Chat history cleared." });
    }

    [HttpPost("message")]
    public async Task<ActionResult<ChatTurnResponseDto>> SendMessage(
        [FromBody] SendChatMessageRequest request,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Message))
        {
            return BadRequest(new { message = "Message cannot be empty." });
        }

        var caller = await ResolveCallerWithVisitorCookieAsync(createIfMissing: true, ct);
        var response = await _chat.SendMessageAsync(request, caller, ct);
        return Ok(response);
    }

    [HttpPost("stream")]
    public async Task StreamMessage(
        [FromBody] SendChatMessageRequest request,
        CancellationToken ct)
    {
        var caller = await ResolveCallerWithVisitorCookieAsync(createIfMissing: true, ct);

        Response.StatusCode = StatusCodes.Status200OK;
        Response.ContentType = "text/event-stream; charset=utf-8";
        Response.Headers.CacheControl = "no-cache";
        Response.Headers.Connection = "keep-alive";

        try
        {
            await foreach (var chunk in _chat.StreamMessageAsync(request, caller, ct))
            {
                var json = JsonSerializer.Serialize(chunk.Payload, JsonOptions);
                await Response.WriteAsync($"event: {chunk.EventType}\ndata: {json}\n\n", ct);
                await Response.Body.FlushAsync(ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Client closed connection cleanly
        }
        catch (Exception ex)
        {
            var err = JsonSerializer.Serialize(new { message = ex.Message }, JsonOptions);
            await Response.WriteAsync($"event: error\ndata: {err}\n\n", CancellationToken.None);
            await Response.Body.FlushAsync(CancellationToken.None);
        }
    }

    [HttpPost("confirm")]
    public async Task<ActionResult<ChatTurnResponseDto>> ConfirmAction(
        [FromBody] ConfirmChatActionRequest request,
        CancellationToken ct)
    {
        var caller = await ResolveCallerWithVisitorCookieAsync(createIfMissing: false, ct);
        try
        {
            var result = await _chat.ConfirmPendingActionAsync(request, caller, ct);
            return Ok(result);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    private async Task<ChatCallerIdentity> ResolveCallerWithVisitorCookieAsync(bool createIfMissing, CancellationToken ct)
    {
        string? visitorId = Request.Cookies.TryGetValue(VisitorCookieName, out var existingCookie) &&
                            !string.IsNullOrWhiteSpace(existingCookie)
            ? existingCookie.Trim()
            : null;

        if (User.Identity?.IsAuthenticated != true && visitorId is null && createIfMissing)
        {
            visitorId = Guid.NewGuid().ToString("N");
            Response.Cookies.Append(VisitorCookieName, visitorId, new CookieOptions
            {
                HttpOnly = true,
                SameSite = SameSiteMode.Lax,
                Secure = Request.IsHttps,
                Expires = DateTimeOffset.UtcNow.AddDays(30)
            });
        }

        return await _capabilities.ResolveCallerAsync(User, visitorId, ct);
    }
}
