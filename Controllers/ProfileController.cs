using System.Security.Claims;
using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.DTOs.Profile;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Facebook;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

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
    ILogger<ProfileController> logger) : ControllerBase
{
    private readonly UserManager<ApplicationUser> _userManager = userManager;
    private readonly SignInManager<ApplicationUser> _signInManager = signInManager;
    private readonly ApplicationDbContext _dbContext = dbContext;
    private readonly ICloudinaryService _cloudinaryService = cloudinaryService;
    private readonly IConfiguration _configuration = configuration;
    private readonly ILogger<ProfileController> _logger = logger;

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
                Status = b.Status == BookingStatus.Confirmed ? "Confirmed" :
                         b.Status == BookingStatus.Completed ? "Completed" :
                         b.Status == BookingStatus.Cancelled ? "Cancelled" : "Pending",
                Amount = b.TotalPrice ,
                Currency = "৳"
            })
            .ToListAsync();

        var response = MapToProfileResponse(user, profile, logins, hasPassword, recentBookings);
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
    // PRIVATE HELPERS
    // =========================================================

    private async Task<UserProfile> GetOrCreateProfileAsync(string userId)
    {
        var profile = await _dbContext.UserProfiles.FirstOrDefaultAsync(p => p.UserId == userId);
        if (profile is null)
        {
            profile = new UserProfile
            {
                UserId = userId,
                LoyaltyTier = "Guest",
                LoyaltyPoints = 0,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };
            _dbContext.UserProfiles.Add(profile);
            await _dbContext.SaveChangesAsync();
        }

        return profile;
    }

    private static ProfileResponseDto MapToProfileResponse(
        ApplicationUser user,
        UserProfile profile,
        IList<UserLoginInfo> logins,
        bool hasPassword,
        List<GuestBookingProfileDto>? bookings = null)
    {
        var connected = MapConnectedAccounts(logins);
        var accountCount = logins.Count + (hasPassword ? 1 : 0);
        if (accountCount == 0) accountCount = 1;

        return new ProfileResponseDto
        {
            Id = user.Id,
            Name = user.FullName,
            PreferredName = profile.PreferredName,
            Email = user.Email ?? string.Empty,
            EmailVerified = user.EmailConfirmed,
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
            LoyaltyTier = profile.LoyaltyTier,
            LoyaltyPoints = profile.LoyaltyPoints,
            ConnectedAccounts = connected,
            NotificationPreferences = new NotificationPreferencesDto(),
            Bookings = bookings ?? [],
            Activities = [],
            ReviewCount = 0,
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
