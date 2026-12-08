using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Controllers;

[Route("api/push")]
[ApiController]
public class PushSubscriptionsController(
    ApplicationDbContext dbContext,
    INotificationDispatcher notificationDispatcher) : ControllerBase
{
    private readonly ApplicationDbContext _dbContext = dbContext;
    private readonly INotificationDispatcher _notificationDispatcher = notificationDispatcher;

    public sealed class SubscribePushRequest
    {
        [Required]
        public string Endpoint { get; set; } = string.Empty;

        [Required]
        public PushKeysDto Keys { get; set; } = new();
    }

    public sealed class PushKeysDto
    {
        [Required]
        public string P256dh { get; set; } = string.Empty;

        [Required]
        public string Auth { get; set; } = string.Empty;
    }

    public sealed class UnsubscribePushRequest
    {
        [Required]
        public string Endpoint { get; set; } = string.Empty;
    }

    [HttpGet("vapid-public-key")]
    [AllowAnonymous]
    public async Task<IActionResult> GetVapidPublicKey(CancellationToken cancellationToken)
    {
        var publicKey = await _notificationDispatcher.GetVapidPublicKeyAsync(cancellationToken);
        return Ok(new { publicKey });
    }

    [HttpPost("subscribe")]
    [Authorize]
    public async Task<IActionResult> Subscribe(
        [FromBody] SubscribePushRequest request,
        CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized();
        }

        if (string.IsNullOrWhiteSpace(request.Endpoint) ||
            string.IsNullOrWhiteSpace(request.Keys?.P256dh) ||
            string.IsNullOrWhiteSpace(request.Keys?.Auth))
        {
            return BadRequest(new { message = "Valid push subscription endpoint and keys are required." });
        }

        var endpoint = request.Endpoint.Trim();
        var existing = await _dbContext.PushSubscriptions
            .FirstOrDefaultAsync(s => s.Endpoint == endpoint, cancellationToken);

        var userAgent = Request.Headers.UserAgent.ToString();
        if (userAgent.Length > 500) userAgent = userAgent[..500];

        if (existing is null)
        {
            _dbContext.PushSubscriptions.Add(new PushSubscription
            {
                UserId = userId,
                Endpoint = endpoint,
                P256dh = request.Keys.P256dh.Trim(),
                Auth = request.Keys.Auth.Trim(),
                UserAgent = userAgent,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });
        }
        else
        {
            existing.UserId = userId;
            existing.P256dh = request.Keys.P256dh.Trim();
            existing.Auth = request.Keys.Auth.Trim();
            existing.UserAgent = userAgent;
            existing.UpdatedAt = DateTime.UtcNow;
        }

        // Also enable PushNotificationsEnabled in UserProfile when user explicitly subscribes
        var profile = await _dbContext.UserProfiles.FirstOrDefaultAsync(p => p.UserId == userId, cancellationToken);
        if (profile is not null && !profile.PushNotificationsEnabled)
        {
            profile.PushNotificationsEnabled = true;
            profile.UpdatedAt = DateTime.UtcNow;
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        return Ok(new { subscribed = true, message = "Push notifications enabled for this browser." });
    }

    [HttpPost("unsubscribe")]
    [Authorize]
    public async Task<IActionResult> Unsubscribe(
        [FromBody] UnsubscribePushRequest request,
        CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized();
        }

        var endpoint = request.Endpoint?.Trim();
        if (string.IsNullOrWhiteSpace(endpoint))
        {
            return BadRequest(new { message = "Endpoint is required." });
        }

        var subs = await _dbContext.PushSubscriptions
            .Where(s => s.UserId == userId && s.Endpoint == endpoint)
            .ToListAsync(cancellationToken);

        if (subs.Count > 0)
        {
            _dbContext.PushSubscriptions.RemoveRange(subs);
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        return Ok(new { subscribed = false, message = "Push notifications unsubscribed for this device." });
    }

    [HttpPost("test")]
    [Authorize]
    public async Task<IActionResult> SendTestPush(CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized();
        }

        await _notificationDispatcher.DispatchToUserAsync(
            userId,
            new NotificationDispatchRequest(
                Title: "Hotel Velora Push Test",
                Message: "Browser push notifications and live alerts are active for your account.",
                Type: "system",
                Link: "/profile"
            ),
            NotificationCategory.General,
            saveToDatabase: true,
            cancellationToken: cancellationToken);

        return Ok(new { message = "Test notification dispatched." });
    }
}
