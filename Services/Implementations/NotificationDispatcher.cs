using System.Net;
using System.Text.Json;
using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.Data.Configurations;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Entities.Authorization;
using Hotel_Management_System_Backend_dotNet.Hubs;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WebPush;
using WebPushSub = WebPush.PushSubscription;

namespace Hotel_Management_System_Backend_dotNet.Services.Implementations;

public sealed class NotificationDispatcher(
    ApplicationDbContext dbContext,
    UserManager<ApplicationUser> userManager,
    IHubContext<DashboardHub> hubContext,
    IEmailService emailService,
    IHotelSettingsService hotelSettingsService,
    IOptions<VapidSettings> vapidOptions,
    IConfiguration configuration,
    ILogger<NotificationDispatcher> logger) : INotificationDispatcher
{
    private readonly ApplicationDbContext _dbContext = dbContext;
    private readonly UserManager<ApplicationUser> _userManager = userManager;
    private readonly IHubContext<DashboardHub> _hubContext = hubContext;
    private readonly IEmailService _emailService = emailService;
    private readonly IHotelSettingsService _hotelSettingsService = hotelSettingsService;
    private readonly VapidSettings _vapidOptions = vapidOptions.Value ?? new VapidSettings();
    private readonly IConfiguration _configuration = configuration;
    private readonly ILogger<NotificationDispatcher> _logger = logger;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private async Task<VapidDetails> GetOrEnsureVapidDetailsAsync(CancellationToken cancellationToken)
    {
        var hotelSettings = await _hotelSettingsService.GetHotelSettingsAsync(cancellationToken);
        var subject = !string.IsNullOrWhiteSpace(_vapidOptions.Subject)
            ? _vapidOptions.Subject
            : $"mailto:{hotelSettings.Email}";
        var publicKey = _vapidOptions.PublicKey;
        var privateKey = _vapidOptions.PrivateKey;

        if (string.IsNullOrWhiteSpace(publicKey) || string.IsNullOrWhiteSpace(privateKey))
        {
            var pubSetting = await _dbContext.SystemSettings
                .FirstOrDefaultAsync(s => s.Key == "Vapid_PublicKey", cancellationToken);
            var privSetting = await _dbContext.SystemSettings
                .FirstOrDefaultAsync(s => s.Key == "Vapid_PrivateKey", cancellationToken);

            if (pubSetting is not null && privSetting is not null &&
                !string.IsNullOrWhiteSpace(pubSetting.Value) &&
                !string.IsNullOrWhiteSpace(privSetting.Value))
            {
                publicKey = pubSetting.Value;
                privateKey = privSetting.Value;
            }
            else
            {
                var keys = VapidHelper.GenerateVapidKeys();
                publicKey = keys.PublicKey;
                privateKey = keys.PrivateKey;

                var now = DateTime.UtcNow;
                if (pubSetting is null)
                    _dbContext.SystemSettings.Add(new SystemSetting { Key = "Vapid_PublicKey", Value = publicKey, UpdatedAt = now });
                else
                    pubSetting.Value = publicKey;

                if (privSetting is null)
                    _dbContext.SystemSettings.Add(new SystemSetting { Key = "Vapid_PrivateKey", Value = privateKey, UpdatedAt = now });
                else
                    privSetting.Value = privateKey;

                await _dbContext.SaveChangesAsync(cancellationToken);
            }
        }

        return new VapidDetails(subject, publicKey, privateKey);
    }

    public async Task<string> GetVapidPublicKeyAsync(CancellationToken cancellationToken = default)
    {
        var details = await GetOrEnsureVapidDetailsAsync(cancellationToken);
        return details.PublicKey;
    }

    public async Task<(bool EmailAllowed, bool PushAllowed)> GetChannelPermissionsAsync(
        string? userId,
        NotificationCategory category,
        CancellationToken cancellationToken = default)
    {
        // Security alerts are always sent to protect accounts
        if (category == NotificationCategory.SecurityAlerts)
        {
            if (string.IsNullOrWhiteSpace(userId))
                return (true, true);

            var secProfile = await _dbContext.UserProfiles
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.UserId == userId, cancellationToken);

            return (true, secProfile?.PushNotificationsEnabled ?? true);
        }

        if (string.IsNullOrWhiteSpace(userId))
        {
            return (true, true);
        }

        var profile = await _dbContext.UserProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.UserId == userId, cancellationToken);

        if (profile is null)
        {
            return (true, true);
        }

        bool categoryAllowed = category switch
        {
            NotificationCategory.BookingUpdates => profile.BookingUpdatesEnabled,
            NotificationCategory.PromotionalOffers => profile.PromotionalOffersEnabled,
            NotificationCategory.ReviewReminders => profile.ReviewRemindersEnabled,
            NotificationCategory.SecurityAlerts => true,
            _ => true
        };

        return (
            profile.EmailNotificationsEnabled && categoryAllowed,
            profile.PushNotificationsEnabled && categoryAllowed
        );
    }

    public async Task DispatchToUserAsync(
        string userId,
        NotificationDispatchRequest request,
        NotificationCategory category = NotificationCategory.General,
        bool saveToDatabase = true,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(userId)) return;

        Notification? entity = null;
        if (saveToDatabase)
        {
            entity = new Notification
            {
                UserId = userId,
                TargetRole = "Guest",
                Title = request.Title,
                Message = request.Message,
                Type = request.Type,
                Link = request.Link,
                IsRead = false,
                CreatedAt = DateTime.UtcNow
            };
            _dbContext.Notifications.Add(entity);
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var (_, pushAllowed) = await GetChannelPermissionsAsync(userId, category, cancellationToken);

        var signalRPayload = new
        {
            id = entity?.Id.ToString() ?? Guid.NewGuid().ToString(),
            intId = entity?.Id ?? 0,
            title = request.Title,
            message = request.Message,
            type = request.Type,
            link = request.Link,
            read = false,
            isRead = false,
            timestamp = "Just now",
            createdAt = entity?.CreatedAt ?? DateTime.UtcNow,
            pushEnabled = pushAllowed
        };

        try
        {
            await _hubContext.Clients
                .Group(DashboardHub.UserGroup(userId))
                .SendAsync("ReceiveNotification", signalRPayload, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "SignalR notification broadcast failed for user {UserId}", userId);
        }

        if (pushAllowed)
        {
            await SendWebPushToUserAsync(userId, request, cancellationToken);
        }
    }

    public async Task DispatchToStaffAsync(
        NotificationDispatchRequest request,
        string targetRole = "Staff",
        bool saveToDatabase = true,
        CancellationToken cancellationToken = default)
    {
        Notification? entity = null;
        if (saveToDatabase)
        {
            entity = new Notification
            {
                TargetRole = targetRole,
                Title = request.Title,
                Message = request.Message,
                Type = request.Type,
                Link = request.Link,
                IsRead = false,
                CreatedAt = DateTime.UtcNow
            };
            _dbContext.Notifications.Add(entity);
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var signalRPayload = new
        {
            id = entity?.Id.ToString() ?? Guid.NewGuid().ToString(),
            intId = entity?.Id ?? 0,
            title = request.Title,
            message = request.Message,
            type = request.Type,
            link = request.Link,
            read = false,
            isRead = false,
            timestamp = "Just now",
            createdAt = entity?.CreatedAt ?? DateTime.UtcNow,
            pushEnabled = true
        };

        // Send SignalR + Web Push to targeted staff roles (or all PMS staff when targetRole == "Staff" / "All")
        var targetRoleTokens = (targetRole ?? "Staff")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var targetUserIds = await GetStaffUserIdsAsync(targetRoleTokens, cancellationToken);
        if (targetUserIds.Count > 0)
        {
            var disabledPushUsers = await _dbContext.UserProfiles
                .AsNoTracking()
                .Where(p => targetUserIds.Contains(p.UserId) && !p.PushNotificationsEnabled)
                .Select(p => p.UserId)
                .ToListAsync(cancellationToken);

            var eligibleUserIds = targetUserIds.Except(disabledPushUsers).ToList();

            foreach (var staffId in targetUserIds)
            {
                try
                {
                    await _hubContext.Clients
                        .Group(DashboardHub.UserGroup(staffId))
                        .SendAsync("ReceiveNotification", signalRPayload, cancellationToken);
                }
                catch
                {
                    // Ignore transient SignalR failure per connection
                }
            }

            if (eligibleUserIds.Count > 0)
            {
                var subs = await _dbContext.PushSubscriptions
                    .Where(s => eligibleUserIds.Contains(s.UserId))
                    .ToListAsync(cancellationToken);

                await SendWebPushToSubscriptionsAsync(subs, request, cancellationToken);
            }
        }
    }

    public async Task SendWebPushToUserAsync(
        string userId,
        NotificationDispatchRequest request,
        CancellationToken cancellationToken = default)
    {
        var subs = await _dbContext.PushSubscriptions
            .Where(s => s.UserId == userId)
            .ToListAsync(cancellationToken);

        if (subs.Count == 0) return;

        await SendWebPushToSubscriptionsAsync(subs, request, cancellationToken);
    }

    public async Task BroadcastOfferToGuestsAsync(
        Offer offer,
        string? roomName,
        CancellationToken cancellationToken = default)
    {
        if (!offer.IsActive) return;

        var frontendBase = (_configuration["Frontend:BaseUrl"] ?? "http://localhost:3000").TrimEnd('/');
        var relativeUrl = offer.RoomId.HasValue
            ? $"/rooms/{offer.RoomId.Value}?offerId={offer.Id}"
            : !string.IsNullOrWhiteSpace(offer.Category)
                ? $"/rooms?category={Uri.EscapeDataString(offer.Category)}&offerId={offer.Id}"
                : $"/offers";

        var targetUrl = $"{frontendBase}{relativeUrl}";

        // Identify staff user IDs so staff accounts (even if also having Guest role) are excluded
        var staffIds = await GetStaffUserIdsAsync(cancellationToken);
        var guestUsers = await _userManager.GetUsersInRoleAsync(Roles.Guest);
        var pureGuests = guestUsers
            .Where(u => !staffIds.Contains(u.Id) && !string.IsNullOrWhiteSpace(u.Email))
            .ToList();

        if (pureGuests.Count == 0) return;

        var guestIds = pureGuests.Select(g => g.Id).ToList();
        var profiles = await _dbContext.UserProfiles
            .AsNoTracking()
            .Where(p => guestIds.Contains(p.UserId))
            .ToDictionaryAsync(p => p.UserId, cancellationToken);

        var discountPct = offer.DiscountPercentage ?? 10;
        var offerPayload = new OfferEmailPayload(
            OfferId: offer.Id,
            Title: offer.Title,
            Description: offer.Description,
            DiscountPercentage: discountPct,
            Code: offer.Code,
            RoomName: roomName,
            RoomId: offer.RoomId,
            Category: offer.Category,
            ImageUrl: offer.ImageUrl,
            ValidUntil: offer.ValidUntil,
            TargetUrl: targetUrl
        );

        var pushReq = new NotificationDispatchRequest(
            Title: $"New Offer: {offer.Discount} — {offer.Title}",
            Message: string.IsNullOrWhiteSpace(offer.Description)
                ? $"Save {discountPct}% on your next stay at Hotel Velora!"
                : offer.Description,
            Type: "system",
            Link: relativeUrl
        );

        var notificationsToSave = new List<Notification>();
        var pushEligibleGuestIds = new List<string>();
        var emailTargets = new List<ApplicationUser>();

        foreach (var guest in pureGuests)
        {
            profiles.TryGetValue(guest.Id, out var profile);
            var promoAllowed = profile?.PromotionalOffersEnabled ?? true;
            var emailAllowed = (profile?.EmailNotificationsEnabled ?? true) && promoAllowed;
            var pushAllowed = (profile?.PushNotificationsEnabled ?? true) && promoAllowed;

            if (emailAllowed)
            {
                emailTargets.Add(guest);
            }

            notificationsToSave.Add(new Notification
            {
                UserId = guest.Id,
                TargetRole = "Guest",
                Title = pushReq.Title,
                Message = pushReq.Message,
                Type = "system",
                Link = relativeUrl,
                IsRead = false,
                CreatedAt = DateTime.UtcNow
            });

            if (pushAllowed)
            {
                pushEligibleGuestIds.Add(guest.Id);
            }
        }

        if (notificationsToSave.Count > 0)
        {
            _dbContext.Notifications.AddRange(notificationsToSave);
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        // Send SignalR + Web Push for push-eligible guests
        foreach (var guestId in pushEligibleGuestIds)
        {
            try
            {
                await _hubContext.Clients
                    .Group(DashboardHub.UserGroup(guestId))
                    .SendAsync("ReceiveNotification", new
                    {
                        id = Guid.NewGuid().ToString(),
                        title = pushReq.Title,
                        message = pushReq.Message,
                        type = "system",
                        link = relativeUrl,
                        read = false,
                        isRead = false,
                        timestamp = "Just now",
                        createdAt = DateTime.UtcNow,
                        pushEnabled = true
                    }, cancellationToken);
            }
            catch
            {
                // Ignore transient SignalR failure
            }
        }

        if (pushEligibleGuestIds.Count > 0)
        {
            var subs = await _dbContext.PushSubscriptions
                .Where(s => pushEligibleGuestIds.Contains(s.UserId))
                .ToListAsync(cancellationToken);

            await SendWebPushToSubscriptionsAsync(subs, pushReq, cancellationToken);
        }

        // Send emails safely per recipient
        foreach (var guest in emailTargets)
        {
            if (cancellationToken.IsCancellationRequested) break;
            try
            {
                await _emailService.SendPromotionalOfferAsync(
                    guest.Email!,
                    guest.FullName,
                    offerPayload,
                    cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to send offer email to guest {Email}", guest.Email);
            }
        }
    }

    private Task<HashSet<string>> GetStaffUserIdsAsync(CancellationToken cancellationToken) =>
        GetStaffUserIdsAsync(null, cancellationToken);

    private async Task<HashSet<string>> GetStaffUserIdsAsync(
        string[]? roleTokens,
        CancellationToken cancellationToken)
    {
        string[] staffRoleNames;
        if (roleTokens is null || roleTokens.Length == 0 ||
            roleTokens.Any(t => string.Equals(t, "Staff", StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(t, "All", StringComparison.OrdinalIgnoreCase)))
        {
            staffRoleNames = Roles.PmsRoles;
        }
        else
        {
            staffRoleNames = roleTokens
                .Where(t => !string.IsNullOrWhiteSpace(t))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }

        var roleIds = await _dbContext.Roles
            .Where(r => r.Name != null && staffRoleNames.Contains(r.Name))
            .Select(r => r.Id)
            .ToListAsync(cancellationToken);

        if (roleIds.Count == 0) return [];

        var userIds = await _dbContext.UserRoles
            .Where(ur => roleIds.Contains(ur.RoleId))
            .Select(ur => ur.UserId)
            .Distinct()
            .ToListAsync(cancellationToken);

        return userIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private async Task SendWebPushToSubscriptionsAsync(
        List<Entities.PushSubscription> subscriptions,
        NotificationDispatchRequest request,
        CancellationToken cancellationToken)
    {
        if (subscriptions.Count == 0) return;

        VapidDetails vapidDetails;
        try
        {
            vapidDetails = await GetOrEnsureVapidDetailsAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "VAPID keys unavailable; skipping web push delivery.");
            return;
        }

        var payloadJson = JsonSerializer.Serialize(new
        {
            title = request.Title,
            body = request.Message,
            url = request.Link ?? "/",
            type = request.Type,
            tag = $"velora-{request.Type}-{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}"
        }, JsonOptions);

        using var client = new WebPushClient();
        var expiredSubs = new List<Entities.PushSubscription>();

        foreach (var sub in subscriptions)
        {
            try
            {
                var pushSub = new WebPushSub(sub.Endpoint, sub.P256dh, sub.Auth);
                await client.SendNotificationAsync(pushSub, payloadJson, vapidDetails, cancellationToken);
            }
            catch (WebPushException ex) when (ex.StatusCode == HttpStatusCode.Gone || ex.StatusCode == HttpStatusCode.NotFound)
            {
                expiredSubs.Add(sub);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Web Push delivery failed for subscription {SubscriptionId}", sub.Id);
            }
        }

        if (expiredSubs.Count > 0)
        {
            _dbContext.PushSubscriptions.RemoveRange(expiredSubs);
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
    }
}
