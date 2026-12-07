using System.Net.Mail;
using System.Security.Claims;
using System.ComponentModel.DataAnnotations;
using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.DTOs.Profile;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Entities.Authorization;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Facebook;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Hotel_Management_System_Backend_dotNet.Controllers;

[ApiController]
[Route("api/profile")]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class ProfileController(
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager,
    ApplicationDbContext dbContext,
    ICloudinaryService cloudinaryService,
    IConfiguration configuration,
    ILogger<ProfileController> logger,
    IMemoryCache cache,
    IEmailService emailService,
    IAuditService auditService,
    INotificationDispatcher notificationDispatcher,
    ILoyaltyService loyaltyService) : ControllerBase
{
    private readonly UserManager<ApplicationUser> _userManager = userManager;
    private readonly SignInManager<ApplicationUser> _signInManager = signInManager;
    private readonly ApplicationDbContext _dbContext = dbContext;
    private readonly ICloudinaryService _cloudinaryService = cloudinaryService;
    private readonly IConfiguration _configuration = configuration;
    private readonly ILogger<ProfileController> _logger = logger;
    private readonly IMemoryCache _cache = cache;
    private readonly IEmailService _emailService = emailService;
    private readonly IAuditService _auditService = auditService;
    private readonly INotificationDispatcher _notificationDispatcher = notificationDispatcher;
    private readonly ILoyaltyService _loyaltyService = loyaltyService;

    private const long MaxFileSize = 5 * 1024 * 1024;

    private static readonly HashSet<string> AllowedImageTypes =
    [
        "image/jpeg",
        "image/png",
        "image/webp"
    ];

    // =========================================================
    // GET PROFILE
    // =========================================================
    [HttpGet]
    public async Task<IActionResult> GetProfile()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        var profile = await GetOrCreateProfileAsync(user.Id);
        var logins = await _userManager.GetLoginsAsync(user);
        var hasPassword = await _userManager.HasPasswordAsync(user);

        // If user is connected with Google or logged in with Google, their email is verified by Google.
        var isGoogleConnected = logins.Any(l => l.LoginProvider.Equals("Google", StringComparison.OrdinalIgnoreCase));
        if (isGoogleConnected && !user.EmailConfirmed)
        {
            user.EmailConfirmed = true;
            await _userManager.UpdateAsync(user);
        }

        var recentBookings = await _dbContext.Bookings
            .AsNoTracking()
            .Include(b => b.Room)
            .Where(b => b.UserId == user.Id)
            .OrderByDescending(b => b.CreatedAt)
            .Take(5)
            .Select(b => new GuestBookingProfileDto
            {
                Id = b.Id.ToString(),
                HotelName = "Velora Hotels & Suites",
                RoomName = b.Room != null ? b.Room.Name : "Room",
                CheckIn = b.CheckInDate.ToString("yyyy-MM-dd"),
                CheckOut = b.CheckOutDate.ToString("yyyy-MM-dd"),
                Status = b.Status == BookingStatus.CheckedIn ? "Checked In" :
                         b.Status == BookingStatus.Confirmed ? "Confirmed" :
                         b.Status == BookingStatus.Completed ? "Completed" :
                         b.Status == BookingStatus.Cancelled ? "Cancelled" :
                         b.Status == BookingStatus.NoShow ? "No-Show" : "Pending",
                Amount = b.TotalPrice ,
                Currency = "৳"
            })
            .ToListAsync();

        var userGuid = Guid.TryParse(user.Id, out var g) ? g : Guid.Empty;
        var reviewCount = await _dbContext.Reviews.CountAsync(r => r.UserId == userGuid);

        var response = MapToProfileResponse(user, profile, logins, hasPassword, recentBookings, reviewCount);
        return Ok(response);
    }

    // =========================================================
    // UPDATE PROFILE
    // =========================================================
    [HttpPut]
    public async Task<IActionResult> UpdateProfile([FromBody] UpdateProfileRequestDto request)
    {
        if (request is null)
        {
            return BadRequest(new { message = "Invalid profile data." });
        }

        var user = await _userManager.GetUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        // 1. Update Identity user info
        user.FullName = request.Name.Trim();
        user.PhoneNumber = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim();

        var userUpdateResult = await _userManager.UpdateAsync(user);
        if (!userUpdateResult.Succeeded)
        {
            return BadRequest(new
            {
                message = "Could not update user information.",
                errors = userUpdateResult.Errors.Select(e => e.Description)
            });
        }

        // 2. Update Profile DB info
        var profile = await GetOrCreateProfileAsync(user.Id);

        profile.PreferredName = string.IsNullOrWhiteSpace(request.PreferredName) ? null : request.PreferredName.Trim();
        profile.NationalId = string.IsNullOrWhiteSpace(request.NationalId) ? null : request.NationalId.Trim();
        profile.PassportNumber = string.IsNullOrWhiteSpace(request.PassportNumber) ? null : request.PassportNumber.Trim();

        if (!string.IsNullOrWhiteSpace(request.DateOfBirth))
        {
            if (DateOnly.TryParse(request.DateOfBirth, out var parsedDob))
            {
                profile.DateOfBirth = parsedDob;
            }
        }
        else
        {
            profile.DateOfBirth = null;
        }

        profile.Address = string.IsNullOrWhiteSpace(request.Address) ? null : request.Address.Trim();
        profile.City = string.IsNullOrWhiteSpace(request.City) ? null : request.City.Trim();
        profile.Country = string.IsNullOrWhiteSpace(request.Country) ? null : request.Country.Trim();
        profile.PostalCode = string.IsNullOrWhiteSpace(request.PostalCode) ? null : request.PostalCode.Trim();
        profile.About = string.IsNullOrWhiteSpace(request.About) ? null : request.About.Trim();

        // Stay preferences
        profile.PreferredRoomType = string.IsNullOrWhiteSpace(request.PreferredRoomType) ? null : request.PreferredRoomType.Trim();
        profile.PreferredBedType = string.IsNullOrWhiteSpace(request.PreferredBedType) ? null : request.PreferredBedType.Trim();
        profile.PreferredFloor = string.IsNullOrWhiteSpace(request.PreferredFloor) ? null : request.PreferredFloor.Trim();
        profile.SmokingPreference = string.IsNullOrWhiteSpace(request.SmokingPreference) ? null : request.SmokingPreference.Trim();
        profile.AccessibilityNeeds = string.IsNullOrWhiteSpace(request.AccessibilityNeeds) ? null : request.AccessibilityNeeds.Trim();

        if (request.FavoriteRoomIds != null)
        {
            profile.SetFavoriteRoomIds(request.FavoriteRoomIds);
        }

        profile.UpdatedAt = DateTime.UtcNow;

        await _dbContext.SaveChangesAsync();

        var logins = await _userManager.GetLoginsAsync(user);
        var hasPassword = await _userManager.HasPasswordAsync(user);

        var response = MapToProfileResponse(user, profile, logins, hasPassword);
        return Ok(response);
    }

    // =========================================================
    // UPDATE PROFILE PICTURE
    // =========================================================
    [HttpPut("picture")]
    [RequestSizeLimit(MaxFileSize)]
    public async Task<IActionResult> UpdateProfilePicture(
        IFormFile file,
        CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            return BadRequest(new
            {
                message = "Please select an image."
            });
        }

        if (file.Length > MaxFileSize)
        {
            return BadRequest(new
            {
                message = "Profile picture must be 5 MB or smaller."
            });
        }

        if (!AllowedImageTypes.Contains(file.ContentType.ToLowerInvariant()))
        {
            return BadRequest(new
            {
                message = "Only JPEG, PNG, and WebP images are allowed."
            });
        }

        var user = await _userManager.GetUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        await using var stream = file.OpenReadStream();

        var uploadResult = await _cloudinaryService.UploadProfilePictureAsync(
            stream,
            file.FileName,
            cancellationToken);

        var oldPublicId = user.ProfilePicturePublicId;

        user.ProfilePictureUrl = uploadResult.SecureUrl;
        user.ProfilePicturePublicId = uploadResult.PublicId;

        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            return StatusCode(
                StatusCodes.Status500InternalServerError,
                new
                {
                    message = "Could not update profile picture.",
                    errors = updateResult.Errors
                });
        }

        var profile = await GetOrCreateProfileAsync(user.Id);
        profile.UpdatedAt = DateTime.UtcNow;
        await _dbContext.SaveChangesAsync();

        if (!string.IsNullOrWhiteSpace(oldPublicId))
        {
            try
            {
                await _cloudinaryService.DeleteImageAsync(oldPublicId, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to delete old profile picture {PublicId} from Cloudinary", oldPublicId);
            }
        }

        return Ok(new
        {
            profilePictureUrl = user.ProfilePictureUrl
        });
    }

    // =========================================================
    // CONNECTED ACCOUNTS
    // =========================================================

    [HttpGet("connected-accounts")]
    public async Task<IActionResult> GetConnectedAccounts()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        var logins = await _userManager.GetLoginsAsync(user);
        var hasPassword = await _userManager.HasPasswordAsync(user);
        var canDisconnect = hasPassword || logins.Count > 1;

        var supported = new (string Key, string Name)[]
        {
            ("google", "Google"),
            ("facebook", "Facebook"),
            ("github", "GitHub"),
            ("linkedin", "LinkedIn")
        };

        var items = supported.Select(p =>
        {
            var isConnected = logins.Any(l => l.LoginProvider.Equals(p.Key, StringComparison.OrdinalIgnoreCase) ||
                                              l.LoginProvider.Equals(p.Name, StringComparison.OrdinalIgnoreCase));
            return new ConnectedAccountItemDto
            {
                Provider = p.Key,
                DisplayName = p.Name,
                Connected = isConnected,
                CanDisconnect = isConnected && canDisconnect
            };
        }).ToList();

        var flags = MapConnectedAccounts(logins);

        return Ok(new
        {
            accounts = items,
            flags
        });
    }

    [HttpGet("connected-accounts/link/{provider}")]
    public async Task<IActionResult> LinkAccount(string provider)
    {
        var scheme = NormalizeProviderScheme(provider);
        if (scheme is null)
        {
            return BadRequest(new
            {
                message = $"External login provider '{provider}' is not supported."
            });
        }

        var user = await _userManager.GetUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        var redirectUri = "/api/profile/connected-accounts/link-callback";
        var properties = _signInManager.ConfigureExternalAuthenticationProperties(
            scheme,
            redirectUri,
            user.Id);

        return Challenge(properties, scheme);
    }

    [HttpGet("connected-accounts/link-callback")]
    public async Task<IActionResult> LinkAccountCallback()
    {
        var user = await _userManager.GetUserAsync(User);
        var externalInfo = await _signInManager.GetExternalLoginInfoAsync();

        if (user is null && externalInfo?.AuthenticationProperties?.Items.TryGetValue("XsrfId", out var userId) == true && !string.IsNullOrWhiteSpace(userId))
        {
            user = await _userManager.FindByIdAsync(userId);
        }

        if (user is null)
        {
            return Redirect($"{GetFrontendBaseUrl()}/profile?connectError=" + Uri.EscapeDataString("User authentication could not be verified."));
        }

        if (externalInfo is null)
        {
            return Redirect($"{GetFrontendBaseUrl()}/profile?connectError=" + Uri.EscapeDataString("Could not read external account details."));
        }

        // Check if another user has already connected this provider account
        var existingUserWithLogin = await _userManager.FindByLoginAsync(externalInfo.LoginProvider, externalInfo.ProviderKey);
        if (existingUserWithLogin is not null && existingUserWithLogin.Id != user.Id)
        {
            await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);
            return Redirect($"{GetFrontendBaseUrl()}/profile?connectError=" +
                Uri.EscapeDataString($"This {externalInfo.ProviderDisplayName ?? externalInfo.LoginProvider} account is already connected to another user."));
        }

        var existingLogins = await _userManager.GetLoginsAsync(user);
        var alreadyLinked = existingLogins.Any(l =>
            l.LoginProvider.Equals(externalInfo.LoginProvider, StringComparison.OrdinalIgnoreCase) &&
            l.ProviderKey == externalInfo.ProviderKey);

        if (!alreadyLinked)
        {
            var addLoginResult = await _userManager.AddLoginAsync(user, externalInfo);
            if (!addLoginResult.Succeeded)
            {
                await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);
                var errorMsg = string.Join("; ", addLoginResult.Errors.Select(e => e.Description));
                return Redirect($"{GetFrontendBaseUrl()}/profile?connectError=" + Uri.EscapeDataString(errorMsg));
            }
        }

        // When connecting Google (or any external provider whose email matches user's email),
        // Google guarantees email ownership. Automatically mark email as verified.
        var externalEmail = externalInfo.Principal?.FindFirstValue(ClaimTypes.Email);
        var isGoogle = externalInfo.LoginProvider.Equals("Google", StringComparison.OrdinalIgnoreCase);
        if (isGoogle || (!string.IsNullOrWhiteSpace(externalEmail) && string.Equals(externalEmail, user.Email, StringComparison.OrdinalIgnoreCase)))
        {
            if (!user.EmailConfirmed)
            {
                user.EmailConfirmed = true;
                await _userManager.UpdateAsync(user);
            }
        }

        // Clear temporary external cookie
        await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);

        return Redirect($"{GetFrontendBaseUrl()}/profile?connectSuccess=" + Uri.EscapeDataString(externalInfo.ProviderDisplayName ?? externalInfo.LoginProvider));
    }

    [HttpDelete("connected-accounts/{provider}")]
    [HttpPost("connected-accounts/{provider}/disconnect")]
    public async Task<IActionResult> DisconnectAccount(string provider)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        var logins = await _userManager.GetLoginsAsync(user);
        var login = logins.FirstOrDefault(l =>
            l.LoginProvider.Equals(provider, StringComparison.OrdinalIgnoreCase));

        if (login is null)
        {
            return NotFound(new
            {
                message = $"{provider} is not connected to your account."
            });
        }

        var hasPassword = await _userManager.HasPasswordAsync(user);
        if (!hasPassword && logins.Count <= 1)
        {
            return BadRequest(new
            {
                message = "You cannot disconnect your only login method. Please set a password first."
            });
        }

        var result = await _userManager.RemoveLoginAsync(user, login.LoginProvider, login.ProviderKey);
        if (!result.Succeeded)
        {
            return BadRequest(new
            {
                message = $"Could not disconnect {provider}.",
                errors = result.Errors.Select(e => e.Description)
            });
        }

        return Ok(new
        {
            message = $"{provider} disconnected successfully."
        });
    }

    // =========================================================
    // FAVORITES (LOVED ROOMS)
    // =========================================================

    [HttpGet("favorites")]
    public async Task<IActionResult> GetFavorites()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        var profile = await GetOrCreateProfileAsync(user.Id);
        return Ok(new
        {
            favoriteRoomIds = profile.GetFavoriteRoomIds()
        });
    }

    [HttpPost("favorites/toggle/{roomId}")]
    public async Task<IActionResult> ToggleFavorite(string roomId)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        if (string.IsNullOrWhiteSpace(roomId))
        {
            return BadRequest(new { message = "Room id is required." });
        }

        var profile = await GetOrCreateProfileAsync(user.Id);
        var favoriteIds = profile.GetFavoriteRoomIds();

        bool isFavorite;
        var existingIndex = favoriteIds.FindIndex(id => id.Equals(roomId.Trim(), StringComparison.OrdinalIgnoreCase));
        if (existingIndex >= 0)
        {
            favoriteIds.RemoveAt(existingIndex);
            isFavorite = false;
        }
        else
        {
            favoriteIds.Add(roomId.Trim());
            isFavorite = true;
        }

        profile.SetFavoriteRoomIds(favoriteIds);
        profile.UpdatedAt = DateTime.UtcNow;
        await _dbContext.SaveChangesAsync();

        return Ok(new
        {
            roomId = roomId.Trim(),
            isFavorite,
            favoriteRoomIds = favoriteIds
        });
    }

    public sealed class SyncFavoritesRequestDto
    {
        public List<string> FavoriteRoomIds { get; set; } = [];
    }

    [HttpPut("favorites/sync")]
    public async Task<IActionResult> SyncFavorites([FromBody] SyncFavoritesRequestDto request)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        var profile = await GetOrCreateProfileAsync(user.Id);
        var current = profile.GetFavoriteRoomIds();
        var incoming = request?.FavoriteRoomIds ?? [];
        var merged = current.Concat(incoming).Where(id => !string.IsNullOrWhiteSpace(id)).Select(id => id.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        profile.SetFavoriteRoomIds(merged);
        profile.UpdatedAt = DateTime.UtcNow;
        await _dbContext.SaveChangesAsync();

        return Ok(new
        {
            favoriteRoomIds = merged
        });
    }

    // =========================================================
    // EMAIL VERIFICATION (FREE)
    // =========================================================

    [HttpPost("verify-email/send-code")]
    public async Task<IActionResult> SendEmailVerificationCode(CancellationToken cancellationToken)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        if (user.EmailConfirmed)
        {
            return BadRequest(new { message = "Your email address is already verified." });
        }

        if (string.IsNullOrWhiteSpace(user.Email))
        {
            return BadRequest(new { message = "No email address found for this user." });
        }

        // Generate 6-digit numeric token using ASP.NET Core Identity Token Provider
        string code;
        try
        {
            code = await _userManager.GenerateTwoFactorTokenAsync(user, "Email");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Identity GenerateTwoFactorTokenAsync fallback to random 6-digit code.");
            code = Random.Shared.Next(100000, 999999).ToString();
        }

        // Cache code with 10-minute expiry
        var cacheKey = $"email_verify_{user.Id}";
        _cache.Set(cacheKey, code, TimeSpan.FromMinutes(10));

        // Dispatch real email via MailKit SMTP
        try
        {
            await _emailService.SendVerificationCodeAsync(
                user.Email,
                code,
                cancellationToken
            );
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send email verification code to {Email}", user.Email);
            return StatusCode(500, new
            {
                message = "Failed to dispatch email verification. Please ensure valid SMTP credentials (such as a Gmail 16-character App Password or Brevo/Resend) are configured in appsettings.json under 'EmailSettings'.",
                error = ex.Message
            });
        }

        return Ok(new
        {
            success = true,
            message = $"A verification code has been sent to {user.Email}. Please check your inbox."
        });
    }

    public sealed class ConfirmEmailCodeRequestDto
    {
        [Required]
        public string Code { get; set; } = string.Empty;
    }

    [HttpPost("verify-email/confirm")]
    public async Task<IActionResult> ConfirmEmailVerification([FromBody] ConfirmEmailCodeRequestDto request)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        if (user.EmailConfirmed)
        {
            return Ok(new { success = true, message = "Email is already verified." });
        }

        var submittedCode = request.Code?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(submittedCode))
        {
            return BadRequest(new { message = "Verification code is required." });
        }

        // 1. Verify via ASP.NET Core Identity Token Provider
        bool isValid = false;
        try
        {
            isValid = await _userManager.VerifyTwoFactorTokenAsync(user, "Email", submittedCode);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Identity VerifyTwoFactorTokenAsync fallback to cache check.");
        }

        // 2. Fallback to cache validation
        if (!isValid)
        {
            var cacheKey = $"email_verify_{user.Id}";
            if (_cache.TryGetValue(cacheKey, out string? expectedCode) && expectedCode == submittedCode)
            {
                isValid = true;
                _cache.Remove(cacheKey);
            }
        }

        if (!isValid)
        {
            return BadRequest(new { message = "Invalid or expired verification code. Please check your inbox or request a new code." });
        }

        user.EmailConfirmed = true;
        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            return StatusCode(500, new { message = "Failed to update email verification status in database." });
        }

        _cache.Remove($"email_verify_{user.Id}");

        return Ok(new
        {
            success = true,
            emailVerified = true,
            message = "Email verified successfully!"
        });
    }

    // =========================================================
    // TWO-FACTOR AUTHENTICATION (FREE)
    // =========================================================

    [HttpPost("two-factor/toggle")]
    public async Task<IActionResult> ToggleTwoFactor()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        var nextState = !user.TwoFactorEnabled;
        if (nextState && !user.EmailConfirmed)
        {
            var logins = await _userManager.GetLoginsAsync(user);
            var isGoogleConnected = logins.Any(l => l.LoginProvider.Equals("Google", StringComparison.OrdinalIgnoreCase));
            if (isGoogleConnected)
            {
                user.EmailConfirmed = true;
            }
            else
            {
                return BadRequest(new
                {
                    message = "Please verify your email address before enabling two-factor authentication."
                });
            }
        }

        user.TwoFactorEnabled = nextState;
        var result = await _userManager.UpdateAsync(user);
        if (!result.Succeeded)
        {
            return BadRequest(new { message = "Failed to update two-factor authentication." });
        }

        return Ok(new
        {
            success = true,
            twoFactorEnabled = user.TwoFactorEnabled,
            message = user.TwoFactorEnabled
                ? "Two-factor authentication enabled."
                : "Two-factor authentication disabled."
        });
    }

    // =========================================================
    // RESET PASSWORD VIA EMAIL
    // =========================================================

    [HttpPost("reset-password/request")]
    public async Task<IActionResult> RequestPasswordReset(CancellationToken cancellationToken)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        var code = Random.Shared.Next(100000, 999999).ToString();
        var cacheKey = $"reset_pwd_{user.Id}";
        _cache.Set(cacheKey, code, TimeSpan.FromMinutes(15));

        try
        {
            await _emailService.SendPasswordResetCodeAsync(
                toEmail: user.Email!,
                fullName: user.FullName ?? "Guest",
                code: code,
                cancellationToken: cancellationToken
            );
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to send reset password email via SMTP.");
            return StatusCode(StatusCodes.Status502BadGateway, new
            {
                success = false,
                message = "Unable to deliver password reset code right now. Please try again later."
            });
        }

        return Ok(new
        {
            success = true,
            message = $"Password reset code sent to {user.Email}."
        });
    }

    public sealed class ConfirmResetPasswordRequestDto
    {
        [Required]
        public string Code { get; set; } = string.Empty;

        [Required]
        [MinLength(6, ErrorMessage = "New password must be at least 6 characters.")]
        public string NewPassword { get; set; } = string.Empty;
    }

    [HttpPost("reset-password/confirm")]
    public async Task<IActionResult> ConfirmPasswordReset([FromBody] ConfirmResetPasswordRequestDto request)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        var cacheKey = $"reset_pwd_{user.Id}";
        if (!_cache.TryGetValue(cacheKey, out string? expectedCode) || expectedCode != request.Code?.Trim())
        {
            return BadRequest(new { message = "Invalid or expired reset code. Please request a new code." });
        }

        var hasPassword = await _userManager.HasPasswordAsync(user);
        if (hasPassword)
        {
            var removeResult = await _userManager.RemovePasswordAsync(user);
            if (!removeResult.Succeeded)
            {
                return BadRequest(new { message = "Could not clear old password.", errors = removeResult.Errors.Select(e => e.Description) });
            }
        }

        var addResult = await _userManager.AddPasswordAsync(user, request.NewPassword);
        if (!addResult.Succeeded)
        {
            return BadRequest(new { message = "Password does not meet requirements.", errors = addResult.Errors.Select(e => e.Description) });
        }

        _cache.Remove(cacheKey);

        var profile = await _dbContext.UserProfiles.FirstOrDefaultAsync(p => p.UserId == user.Id);
        if (profile is not null)
        {
            profile.LastPasswordChange = DateTime.UtcNow;
            profile.UpdatedAt = DateTime.UtcNow;
            await _dbContext.SaveChangesAsync();
        }

        await _auditService.LogAsync(
            action: "ResetPassword",
            category: "Security",
            entityName: "ApplicationUser",
            entityId: user.Id,
            details: $"User '{user.FullName}' ({user.Email}) completed email password reset",
            actorEmail: user.Email,
            actorName: user.FullName,
            actorId: user.Id
        );

        if (!string.IsNullOrWhiteSpace(user.Email))
        {
            try
            {
                await _emailService.SendSecurityAlertAsync(
                    user.Email,
                    new SecurityAlertEmailPayload(
                        RecipientName: user.FullName,
                        AlertType: SecurityAlertType.PasswordChanged,
                        Details: "Your Hotel Velora account password was reset via email verification.",
                        OccurredAtUtc: DateTime.UtcNow,
                        ActionUrl: $"{GetFrontendBaseUrl()}/profile"
                    ));
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to send password reset security alert email to {Email}", user.Email);
            }
        }

        await _notificationDispatcher.DispatchToUserAsync(
            user.Id,
            new NotificationDispatchRequest(
                Title: "Security Alert: Password Reset",
                Message: "Your account password was reset via email verification.",
                Type: "warning",
                Link: "/profile"
            ),
            NotificationCategory.SecurityAlerts,
            saveToDatabase: true);

        return Ok(new
        {
            success = true,
            message = "Password reset successfully. You can now use your new password."
        });
    }

    // =========================================================
    // NOTIFICATION PREFERENCES
    // =========================================================

    public sealed class UpdateNotificationPreferencesRequestDto
    {
        public bool EmailNotificationsEnabled { get; set; } = true;
        public bool PushNotificationsEnabled { get; set; } = true;
        public bool BookingUpdates { get; set; } = true;
        public bool PromotionalOffers { get; set; } = true;
        public bool ReviewReminders { get; set; } = true;
    }

    [HttpPut("preferences")]
    public async Task<IActionResult> UpdateNotificationPreferences([FromBody] UpdateNotificationPreferencesRequestDto request)
    {
        if (request is null)
        {
            return BadRequest(new { message = "Invalid preferences payload." });
        }

        var user = await _userManager.GetUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        var profile = await GetOrCreateProfileAsync(user.Id);
        profile.EmailNotificationsEnabled = request.EmailNotificationsEnabled;
        profile.PushNotificationsEnabled = request.PushNotificationsEnabled;
        profile.BookingUpdatesEnabled = request.BookingUpdates;
        profile.PromotionalOffersEnabled = request.PromotionalOffers;
        profile.ReviewRemindersEnabled = request.ReviewReminders;
        profile.SecurityAlertsEnabled = true;
        profile.UpdatedAt = DateTime.UtcNow;

        await _dbContext.SaveChangesAsync();

        return Ok(new NotificationPreferencesDto
        {
            EmailNotificationsEnabled = profile.EmailNotificationsEnabled,
            PushNotificationsEnabled = profile.PushNotificationsEnabled,
            BookingUpdates = profile.BookingUpdatesEnabled,
            PromotionalOffers = profile.PromotionalOffersEnabled,
            ReviewReminders = profile.ReviewRemindersEnabled,
            SecurityAlerts = true
        });
    }

    // =========================================================
    // SELF-SERVICE EMAIL CHANGE
    // =========================================================

    public sealed class RequestEmailChangeDto
    {
        [Required]
        public string NewEmail { get; set; } = string.Empty;
        public string? CurrentPassword { get; set; }
    }

    private sealed record PendingEmailChange(string NewEmail, string Code);

    [HttpPost("change-email/request")]
    public async Task<IActionResult> RequestEmailChange(
        [FromBody] RequestEmailChangeDto request,
        CancellationToken cancellationToken)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        var newEmail = request?.NewEmail?.Trim().ToLowerInvariant() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(newEmail) || !MailAddress.TryCreate(newEmail, out _))
        {
            return BadRequest(new { message = "Please enter a valid email address." });
        }

        if (string.Equals(user.Email, newEmail, StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new { message = "New email must be different from your current email address." });
        }

        var hasPassword = await _userManager.HasPasswordAsync(user);
        if (hasPassword)
        {
            if (string.IsNullOrWhiteSpace(request?.CurrentPassword) ||
                !await _userManager.CheckPasswordAsync(user, request.CurrentPassword))
            {
                return BadRequest(new { message = "Current password is incorrect." });
            }
        }

        var existingUser = await _userManager.FindByEmailAsync(newEmail);
        if (existingUser is not null && existingUser.Id != user.Id)
        {
            return Conflict(new { message = "This email address is already associated with another account." });
        }

        var code = Random.Shared.Next(100000, 999999).ToString();
        _cache.Set($"email_change_{user.Id}", new PendingEmailChange(newEmail, code), TimeSpan.FromMinutes(15));

        try
        {
            await _emailService.SendVerificationCodeAsync(newEmail, code, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send email change verification code to {NewEmail}", newEmail);
            return StatusCode(500, new
            {
                message = "Could not send verification code to the new email address. Please verify SMTP settings."
            });
        }

        return Ok(new
        {
            success = true,
            message = $"A 6-digit verification code was sent to {newEmail}."
        });
    }

    public sealed class ConfirmEmailChangeDto
    {
        [Required]
        public string NewEmail { get; set; } = string.Empty;
        [Required]
        public string Code { get; set; } = string.Empty;
    }

    [HttpPost("change-email/confirm")]
    public async Task<IActionResult> ConfirmEmailChange(
        [FromBody] ConfirmEmailChangeDto request,
        CancellationToken cancellationToken)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        var targetEmail = request?.NewEmail?.Trim().ToLowerInvariant() ?? string.Empty;
        var submittedCode = request?.Code?.Trim() ?? string.Empty;

        if (!_cache.TryGetValue($"email_change_{user.Id}", out PendingEmailChange? pending) ||
            pending is null ||
            !string.Equals(pending.NewEmail, targetEmail, StringComparison.OrdinalIgnoreCase) ||
            pending.Code != submittedCode)
        {
            return BadRequest(new { message = "Invalid or expired email verification code." });
        }

        var duplicateUser = await _userManager.FindByEmailAsync(targetEmail);
        if (duplicateUser is not null && duplicateUser.Id != user.Id)
        {
            return Conflict(new { message = "This email address is already in use." });
        }

        var oldEmail = user.Email;
        var oldName = user.FullName;

        user.Email = targetEmail;
        user.UserName = targetEmail;
        user.EmailConfirmed = true;

        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            return BadRequest(new
            {
                message = "Could not update email address.",
                errors = updateResult.Errors.Select(e => e.Description)
            });
        }

        _cache.Remove($"email_change_{user.Id}");
        await _signInManager.RefreshSignInAsync(user);

        await _auditService.LogAsync(
            action: "ChangeEmail",
            category: "Security",
            entityName: "ApplicationUser",
            entityId: user.Id,
            details: $"User '{oldName}' changed email from {oldEmail} to {targetEmail}",
            oldValues: new { Email = oldEmail },
            newValues: new { Email = targetEmail },
            actorEmail: targetEmail,
            actorName: oldName,
            actorId: user.Id
        );

        var alertPayload = new SecurityAlertEmailPayload(
            RecipientName: oldName,
            AlertType: SecurityAlertType.EmailChanged,
            Details: $"The login email address for your Hotel Velora account was changed from {oldEmail} to {targetEmail}.",
            OccurredAtUtc: DateTime.UtcNow,
            OldEmail: oldEmail,
            NewEmail: targetEmail,
            ActionUrl: $"{GetFrontendBaseUrl()}/profile"
        );

        foreach (var recipient in new[] { oldEmail, targetEmail }.Where(e => !string.IsNullOrWhiteSpace(e)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                await _emailService.SendSecurityAlertAsync(recipient!, alertPayload, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to send email change security alert to {Email}", recipient);
            }
        }

        await _notificationDispatcher.DispatchToUserAsync(
            user.Id,
            new NotificationDispatchRequest(
                Title: "Security Alert: Email Changed",
                Message: $"Your account email address was updated to {targetEmail}.",
                Type: "warning",
                Link: "/profile"
            ),
            NotificationCategory.SecurityAlerts,
            saveToDatabase: true,
            cancellationToken: cancellationToken);

        return Ok(new
        {
            success = true,
            email = user.Email,
            emailVerified = true,
            message = "Your email address has been updated successfully."
        });
    }

    // =========================================================
    // SELF-SERVICE ACCOUNT DELETION
    // =========================================================

    public sealed class DeleteAccountRequestDto
    {
        public string? CurrentPassword { get; set; }
        [Required]
        public string ConfirmationText { get; set; } = string.Empty;
    }

    [HttpPost("delete-account")]
    public async Task<IActionResult> DeleteOwnAccount(
        [FromBody] DeleteAccountRequestDto request,
        CancellationToken cancellationToken)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        if (!string.Equals(request?.ConfirmationText?.Trim(), "DELETE", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new { message = "Please type DELETE to confirm permanent account deletion." });
        }

        var roles = await _userManager.GetRolesAsync(user);
        if (roles.Contains(Roles.SuperAdmin))
        {
            var superAdmins = await _userManager.GetUsersInRoleAsync(Roles.SuperAdmin);
            if (superAdmins.Count <= 1)
            {
                return BadRequest(new { message = "Cannot delete the sole SuperAdmin account." });
            }
        }

        var hasPassword = await _userManager.HasPasswordAsync(user);
        if (hasPassword)
        {
            if (string.IsNullOrWhiteSpace(request?.CurrentPassword) ||
                !await _userManager.CheckPasswordAsync(user, request.CurrentPassword))
            {
                return BadRequest(new { message = "Current password is incorrect." });
            }
        }

        var hasActiveStay = await _dbContext.Bookings.AnyAsync(
            b => b.UserId == user.Id && (b.Status == BookingStatus.Confirmed || b.Status == BookingStatus.CheckedIn),
            cancellationToken);
        if (hasActiveStay)
        {
            return BadRequest(new { message = "Accounts with active or upcoming confirmed stays cannot be deleted until checked out or cancelled." });
        }

        var capturedEmail = user.Email;
        var capturedName = user.FullName;
        var capturedId = user.Id;

        var linkedStaff = await _dbContext.StaffMembers.Where(s => s.UserId == capturedId).ToListAsync(cancellationToken);
        foreach (var s in linkedStaff)
        {
            s.UserId = null;
        }
        await _dbContext.SaveChangesAsync(cancellationToken);

        var deleteResult = await _userManager.DeleteAsync(user);
        if (!deleteResult.Succeeded)
        {
            return BadRequest(new
            {
                message = "Could not delete account.",
                errors = deleteResult.Errors.Select(e => e.Description)
            });
        }

        await _signInManager.SignOutAsync();

        await _auditService.LogAsync(
            action: "DeleteOwnAccount",
            category: "Security",
            entityName: "ApplicationUser",
            entityId: capturedId,
            details: $"User '{capturedName}' ({capturedEmail}) permanently deleted their own account",
            oldValues: new { Email = capturedEmail, FullName = capturedName, Roles = roles },
            actorEmail: capturedEmail,
            actorName: capturedName,
            actorId: capturedId
        );

        if (!string.IsNullOrWhiteSpace(capturedEmail))
        {
            try
            {
                await _emailService.SendSecurityAlertAsync(
                    capturedEmail,
                    new SecurityAlertEmailPayload(
                        RecipientName: capturedName,
                        AlertType: SecurityAlertType.AccountDeleted,
                        Details: "Your Hotel Velora account and associated profile access have been permanently deleted.",
                        OccurredAtUtc: DateTime.UtcNow
                    ),
                    cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to send account deletion security alert to {Email}", capturedEmail);
            }
        }

        return Ok(new
        {
            success = true,
            message = "Your account has been permanently deleted."
        });
    }

    // =========================================================
    // PRIVATE HELPERS
    // =========================================================

    private Task<UserProfile> GetOrCreateProfileAsync(string userId)
    {
        return _loyaltyService.EnsureMemberProfileAsync(userId);
    }

    private static ProfileResponseDto MapToProfileResponse(
        ApplicationUser user,
        UserProfile profile,
        IList<UserLoginInfo> logins,
        bool hasPassword,
        List<GuestBookingProfileDto>? bookings = null,
        int reviewCount = 0)
    {
        var connected = MapConnectedAccounts(logins);
        var isGoogleConnected = logins.Any(l => l.LoginProvider.Equals("Google", StringComparison.OrdinalIgnoreCase));
        var accountCount = logins.Count + (hasPassword ? 1 : 0);
        if (accountCount == 0) accountCount = 1;

        return new ProfileResponseDto
        {
            Id = user.Id,
            Name = user.FullName,
            PreferredName = profile.PreferredName,
            Email = user.Email ?? string.Empty,
            EmailVerified = user.EmailConfirmed || isGoogleConnected,
            PhoneNumber = user.PhoneNumber,
            PhoneVerified = user.PhoneNumberConfirmed,
            NationalId = profile.NationalId,
            PassportNumber = profile.PassportNumber,
            DateOfBirth = profile.DateOfBirth?.ToString("yyyy-MM-dd"),
            Address = profile.Address,
            City = profile.City,
            Country = profile.Country,
            PostalCode = profile.PostalCode,
            About = profile.About,
            ProfileImageUrl = user.ProfilePictureUrl,
            MemberSince = user.CreatedAt.ToString("yyyy-MM-dd"),
            TwoFactorEnabled = user.TwoFactorEnabled,
            HasPassword = hasPassword,
            LastPasswordChange = profile.LastPasswordChange?.ToString("o"),
            LastLoginAt = profile.LastLoginAt?.ToString("o"),
            PreferredRoomType = profile.PreferredRoomType,
            PreferredBedType = profile.PreferredBedType,
            PreferredFloor = profile.PreferredFloor,
            SmokingPreference = profile.SmokingPreference,
            AccessibilityNeeds = profile.AccessibilityNeeds,
            FavoriteRoomIds = profile.GetFavoriteRoomIds(),
            MembershipNumber = profile.MembershipNumber,
            LoyaltyTier = profile.LoyaltyTier,
            LoyaltyPoints = profile.LoyaltyPoints,
            LifetimePoints = profile.LifetimePoints,
            IsVip = profile.IsVipOverride ||
                    profile.LoyaltyTier.Equals("Gold", StringComparison.OrdinalIgnoreCase) ||
                    profile.LoyaltyTier.Equals("Platinum", StringComparison.OrdinalIgnoreCase) ||
                    profile.LoyaltyTier.Equals("VIP", StringComparison.OrdinalIgnoreCase),
            IsVipOverride = profile.IsVipOverride,
            VipNotes = profile.VipNotes,
            ConnectedAccounts = connected,
            NotificationPreferences = new NotificationPreferencesDto
            {
                EmailNotificationsEnabled = profile.EmailNotificationsEnabled,
                PushNotificationsEnabled = profile.PushNotificationsEnabled,
                BookingUpdates = profile.BookingUpdatesEnabled,
                PromotionalOffers = profile.PromotionalOffersEnabled,
                ReviewReminders = profile.ReviewRemindersEnabled,
                SecurityAlerts = true
            },
            Bookings = bookings ?? [],
            Activities = [],
            ReviewCount = reviewCount,
            AccountCount = accountCount
        };
    }

    private static ConnectedAccountsDto MapConnectedAccounts(IList<UserLoginInfo> logins)
    {
        return new ConnectedAccountsDto
        {
            Google = logins.Any(l => l.LoginProvider.Equals("Google", StringComparison.OrdinalIgnoreCase)),
            Facebook = logins.Any(l => l.LoginProvider.Equals("Facebook", StringComparison.OrdinalIgnoreCase)),
            LinkedIn = logins.Any(l => l.LoginProvider.Equals("LinkedIn", StringComparison.OrdinalIgnoreCase)),
            GitHub = logins.Any(l => l.LoginProvider.Equals("GitHub", StringComparison.OrdinalIgnoreCase))
        };
    }

    private static string? NormalizeProviderScheme(string provider)
    {
        return provider.Trim().ToLowerInvariant() switch
        {
            "google" => GoogleDefaults.AuthenticationScheme,
            "facebook" => FacebookDefaults.AuthenticationScheme,
            "linkedin" => "LinkedIn",
            "github" => "GitHub",
            _ => null
        };
    }

    private string GetFrontendBaseUrl()
    {
        var baseUrl = _configuration["Frontend:BaseUrl"] ?? "http://localhost:3000";
        return baseUrl.TrimEnd('/');
    }
}
