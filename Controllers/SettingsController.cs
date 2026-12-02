using Hotel_Management_System_Backend_dotNet.Common.Time;
using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Hubs;
using Hotel_Management_System_Backend_dotNet.Services.Implementations;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Controllers;

[Route("api/[controller]")]
[ApiController]
[Authorize]
public class SettingsController(
    ApplicationDbContext context,
    ICloudinaryService cloudinaryService,
    IAuditService auditService,
    IHotelSettingsService hotelSettingsService,
    IHubContext<DashboardHub> hubContext) : ControllerBase
{
    private readonly ApplicationDbContext _context = context;
    private readonly ICloudinaryService _cloudinaryService = cloudinaryService;
    private readonly IAuditService _auditService = auditService;
    private readonly IHotelSettingsService _hotelSettingsService = hotelSettingsService;
    private readonly IHubContext<DashboardHub> _hubContext = hubContext;

    private const string DefaultHeroImageUrl =
        "https://images.unsplash.com/photo-1600607687920-4e2a09cf159d?auto=format&fit=crop&w=2200&q=90";

    private static readonly HashSet<string> AllowedImageTypes =
    [
        "image/jpeg",
        "image/png",
        "image/webp"
    ];

    [HttpGet("hero")]
    [AllowAnonymous]
    public async Task<IActionResult> GetHeroImage(CancellationToken cancellationToken)
    {
        var heroImageSetting = await _context.SystemSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Key == "HeroImage", cancellationToken);

        var publicIdSetting = await _context.SystemSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Key == "HeroImagePublicId", cancellationToken);

        if (heroImageSetting is null || string.IsNullOrWhiteSpace(heroImageSetting.Value))
        {
            return Ok(new
            {
                imageUrl = DefaultHeroImageUrl,
                publicId = (string?)null,
                isCustom = false,
                updatedAt = DateTime.UtcNow
            });
        }

        return Ok(new
        {
            imageUrl = heroImageSetting.Value,
            publicId = publicIdSetting?.Value ?? heroImageSetting.PublicId,
            isCustom = heroImageSetting.Value != DefaultHeroImageUrl,
            updatedAt = heroImageSetting.UpdatedAt
        });
    }

    [HttpPost("hero")]
    [Authorize(Policy = "StaffAccess")]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> UpdateHeroImage(
        [FromForm] IFormFile? file,
        [FromForm] string? imageUrl,
        CancellationToken cancellationToken)
    {
        var heroImageSetting = await _context.SystemSettings
            .FirstOrDefaultAsync(s => s.Key == "HeroImage", cancellationToken);

        var publicIdSetting = await _context.SystemSettings
            .FirstOrDefaultAsync(s => s.Key == "HeroImagePublicId", cancellationToken);

        if (file is not null)
        {
            if (file.Length == 0)
            {
                return BadRequest(new { message = "Selected file is empty." });
            }

            if (file.Length > 15 * 1024 * 1024)
            {
                return BadRequest(new { message = "File size cannot exceed 15 MB." });
            }

            if (!AllowedImageTypes.Contains(file.ContentType.ToLowerInvariant()))
            {
                return BadRequest(new { message = "Invalid file type. Only JPEG, PNG, and WebP are allowed." });
            }

            // Remove existing image from Cloudinary if it exists
            var existingPublicId = publicIdSetting?.Value ?? heroImageSetting?.PublicId;
            if (!string.IsNullOrWhiteSpace(existingPublicId))
            {
                try
                {
                    await _cloudinaryService.DeleteImageAsync(existingPublicId, cancellationToken);
                }
                catch (Exception ex)
                {
                    // Log and proceed so old orphaned asset doesn't block upload
                    Console.WriteLine($"[SettingsController] Failed to delete old hero image: {ex.Message}");
                }
            }

            // Upload new hero image to Cloudinary
            await using var stream = file.OpenReadStream();
            var uploadResult = await _cloudinaryService.UploadHeroImageAsync(stream, file.FileName, cancellationToken);

            var now = DateTime.UtcNow;

            if (heroImageSetting is null)
            {
                heroImageSetting = new SystemSetting
                {
                    Key = "HeroImage",
                    Value = uploadResult.SecureUrl,
                    PublicId = uploadResult.PublicId,
                    UpdatedAt = now
                };
                _context.SystemSettings.Add(heroImageSetting);
            }
            else
            {
                heroImageSetting.Value = uploadResult.SecureUrl;
                heroImageSetting.PublicId = uploadResult.PublicId;
                heroImageSetting.UpdatedAt = now;
            }

            if (publicIdSetting is null)
            {
                publicIdSetting = new SystemSetting
                {
                    Key = "HeroImagePublicId",
                    Value = uploadResult.PublicId,
                    UpdatedAt = now
                };
                _context.SystemSettings.Add(publicIdSetting);
            }
            else
            {
                publicIdSetting.Value = uploadResult.PublicId;
                publicIdSetting.UpdatedAt = now;
            }

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                action: "UpdateHeroImage",
                category: "SystemSettings",
                entityName: "SystemSetting",
                entityId: "HeroImage",
                details: "Updated hero section image via Cloudinary upload",
                newValues: new { ImageUrl = heroImageSetting.Value, PublicId = heroImageSetting.PublicId }
            );

            return Ok(new
            {
                imageUrl = heroImageSetting.Value,
                publicId = heroImageSetting.PublicId,
                isCustom = true,
                updatedAt = heroImageSetting.UpdatedAt,
                message = "Hero section image updated and saved to Cloudinary successfully."
            });
        }

        if (!string.IsNullOrWhiteSpace(imageUrl))
        {
            var now = DateTime.UtcNow;
            if (heroImageSetting is null)
            {
                heroImageSetting = new SystemSetting
                {
                    Key = "HeroImage",
                    Value = imageUrl.Trim(),
                    PublicId = null,
                    UpdatedAt = now
                };
                _context.SystemSettings.Add(heroImageSetting);
            }
            else
            {
                heroImageSetting.Value = imageUrl.Trim();
                heroImageSetting.PublicId = null;
                heroImageSetting.UpdatedAt = now;
            }

            if (publicIdSetting is not null)
            {
                _context.SystemSettings.Remove(publicIdSetting);
            }

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                action: "UpdateHeroImage",
                category: "SystemSettings",
                entityName: "SystemSetting",
                entityId: "HeroImage",
                details: "Updated hero section image via Cloudinary upload",
                newValues: new { ImageUrl = heroImageSetting.Value, PublicId = heroImageSetting.PublicId }
            );

            return Ok(new
            {
                imageUrl = heroImageSetting.Value,
                publicId = (string?)null,
                isCustom = true,
                updatedAt = heroImageSetting.UpdatedAt,
                message = "Hero section image URL updated successfully."
            });
        }

        return BadRequest(new { message = "Please provide an image file or URL to update the hero section." });
    }

    [HttpDelete("hero")]
    [Authorize(Policy = "StaffAccess")]
    public async Task<IActionResult> ResetHeroImage(CancellationToken cancellationToken)
    {
        var heroImageSetting = await _context.SystemSettings
            .FirstOrDefaultAsync(s => s.Key == "HeroImage", cancellationToken);

        var publicIdSetting = await _context.SystemSettings
            .FirstOrDefaultAsync(s => s.Key == "HeroImagePublicId", cancellationToken);

        var existingPublicId = publicIdSetting?.Value ?? heroImageSetting?.PublicId;
        if (!string.IsNullOrWhiteSpace(existingPublicId))
        {
            try
            {
                await _cloudinaryService.DeleteImageAsync(existingPublicId, cancellationToken);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[SettingsController] Failed to delete hero image from Cloudinary: {ex.Message}");
            }
        }

        var now = DateTime.UtcNow;
        if (heroImageSetting is not null)
        {
            heroImageSetting.Value = DefaultHeroImageUrl;
            heroImageSetting.PublicId = null;
            heroImageSetting.UpdatedAt = now;
        }

        if (publicIdSetting is not null)
        {
            _context.SystemSettings.Remove(publicIdSetting);
        }

        await _context.SaveChangesAsync(cancellationToken);

        await _auditService.LogAsync(
            action: "ResetHeroImage",
            category: "SystemSettings",
            entityName: "SystemSetting",
            entityId: "HeroImage",
            details: "Reset hero section image to default template"
        );

        return Ok(new
        {
            imageUrl = DefaultHeroImageUrl,
            publicId = (string?)null,
            isCustom = false,
            updatedAt = now,
            message = "Hero section image reset to default."
        });
    }

    [HttpGet("hotel-info")]
    [AllowAnonymous]
    public async Task<IActionResult> GetHotelInfo(CancellationToken cancellationToken)
    {
        var snapshot = await _hotelSettingsService.GetHotelSettingsAsync(cancellationToken);
        return Ok(snapshot);
    }

    public class UpdateHotelInfoRequest
    {
        public string? HotelName { get; set; }
        public string? Tagline { get; set; }
        public string? Address { get; set; }
        public string? Phone { get; set; }
        public string? Email { get; set; }
        public string? CheckInTime { get; set; }
        public string? CheckOutTime { get; set; }
        public string? Currency { get; set; }
        public string? FrontDeskPhone { get; set; }
        public string? FrontDeskEmail { get; set; }
        public string? PrivacyEmail { get; set; }
        public string? SupportEmail { get; set; }
        public string? FallbackGuestEmail { get; set; }
        public string? FallbackGuestPhone { get; set; }
        public string? FrontDeskHours { get; set; }
        public string? ConciergeHours { get; set; }
        public List<DirectDepartmentContactDto>? DirectDepartments { get; set; }
        public HotelSocialLinksDto? SocialLinks { get; set; }
    }

    private static string SanitizeSocialUrl(string? rawUrl)
    {
        var trimmed = (rawUrl ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(trimmed)) return string.Empty;

        if (!trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = $"https://{trimmed.TrimStart('/')}";
        }

        if (Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            return uri.ToString();
        }

        return string.Empty;
    }

    [HttpPut("hotel-info")]
    [Authorize(Policy = "StaffAccess")]
    public async Task<IActionResult> UpdateHotelInfo([FromBody] UpdateHotelInfoRequest req, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        async Task SetSetting(string key, string? val)
        {
            if (val is null) return;
            var setting = await _context.SystemSettings.FirstOrDefaultAsync(s => s.Key == key, cancellationToken);
            if (setting is null)
            {
                _context.SystemSettings.Add(new SystemSetting { Key = key, Value = val.Trim(), UpdatedAt = now });
            }
            else
            {
                setting.Value = val.Trim();
                setting.UpdatedAt = now;
            }
        }

        await SetSetting("Hotel_Name", req.HotelName);
        await SetSetting("Hotel_Tagline", req.Tagline);
        await SetSetting("Hotel_Address", req.Address);
        await SetSetting("Hotel_Phone", req.Phone);
        await SetSetting("Hotel_Email", req.Email);
        await SetSetting("Hotel_CheckInTime", req.CheckInTime is null ? null : BdTimeHelper.NormalizeToBdAmPm(req.CheckInTime, "2:00 PM"));
        await SetSetting("Hotel_CheckOutTime", req.CheckOutTime is null ? null : BdTimeHelper.NormalizeToBdAmPm(req.CheckOutTime, "12:00 PM"));
        await SetSetting("Hotel_Currency", req.Currency);
        await SetSetting("Hotel_FrontDeskPhone", req.FrontDeskPhone);
        await SetSetting("Hotel_FrontDeskEmail", req.FrontDeskEmail);
        await SetSetting("Hotel_PrivacyEmail", req.PrivacyEmail);
        await SetSetting("Hotel_SupportEmail", req.SupportEmail);
        await SetSetting("Hotel_FallbackGuestEmail", req.FallbackGuestEmail);
        await SetSetting("Hotel_FallbackGuestPhone", req.FallbackGuestPhone);
        await SetSetting("Hotel_FrontDeskHours", req.FrontDeskHours);
        await SetSetting("Hotel_ConciergeHours", req.ConciergeHours);

        if (req.DirectDepartments is not null)
        {
            var sanitizedDepartments = req.DirectDepartments
                .Where(d => !string.IsNullOrWhiteSpace(d.Title) || !string.IsNullOrWhiteSpace(d.Phone) || !string.IsNullOrWhiteSpace(d.Email))
                .Select(d => new DirectDepartmentContactDto
                {
                    Title = (d.Title ?? string.Empty).Trim(),
                    Description = (d.Description ?? string.Empty).Trim(),
                    Phone = (d.Phone ?? string.Empty).Trim(),
                    Email = (d.Email ?? string.Empty).Trim()
                })
                .ToList();

            var deptJson = System.Text.Json.JsonSerializer.Serialize(sanitizedDepartments, HotelSettingsService.JsonOptions);
            await SetSetting("Hotel_DirectDepartments", deptJson);
        }

        if (req.SocialLinks is not null)
        {
            var sanitizedSocials = new HotelSocialLinksDto
            {
                Instagram = SanitizeSocialUrl(req.SocialLinks.Instagram),
                Facebook = SanitizeSocialUrl(req.SocialLinks.Facebook),
                Twitter = SanitizeSocialUrl(req.SocialLinks.Twitter),
                LinkedIn = SanitizeSocialUrl(req.SocialLinks.LinkedIn),
                YouTube = SanitizeSocialUrl(req.SocialLinks.YouTube)
            };

            var socialJson = System.Text.Json.JsonSerializer.Serialize(sanitizedSocials, HotelSettingsService.JsonOptions);
            await SetSetting("Hotel_SocialLinks", socialJson);
        }

        await _context.SaveChangesAsync(cancellationToken);

        await _auditService.LogAsync(
            action: "UpdateHotelInfo",
            category: "SystemSettings",
            entityName: "SystemSetting",
            entityId: "HotelInfo",
            details: $"Updated hotel settings (Name: {req.HotelName ?? "unchanged"}, Phone: {req.Phone ?? "unchanged"}, Departments: {req.DirectDepartments?.Count.ToString() ?? "unchanged"})"
        );

        await _hubContext.Clients.Group(DashboardHub.GroupName).SendAsync(
            "DashboardUpdated",
            new { type = "hotel_settings", timestamp = DateTime.UtcNow },
            cancellationToken);

        var updatedSnapshot = await _hotelSettingsService.GetHotelSettingsAsync(cancellationToken);
        return Ok(new { message = "Hotel information updated successfully.", data = updatedSnapshot });
    }

    private const string ConfirmationPrintTemplateSettingKey = "Booking_ConfirmationPrintTemplate";

    private static readonly System.Text.Json.JsonSerializerOptions TemplateJsonOptions = new()
    {
        PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private static readonly HashSet<string> AllowedTemplateLayouts = new(StringComparer.OrdinalIgnoreCase)
    {
        "editorial",
        "compact",
        "executive"
    };

    private static readonly HashSet<string> AllowedTemplateAccents = new(StringComparer.OrdinalIgnoreCase)
    {
        "slate",
        "emerald",
        "amber"
    };

    public class ConfirmationPrintTemplateDto
    {
        public string LayoutStyle { get; set; } = "editorial";
        public string DocumentTitle { get; set; } = "Official Reservation Confirmation";
        public string HeaderSubnote { get; set; } = "";
        public string AccentTone { get; set; } = "slate";
        public string FooterMessage { get; set; } =
            "Thank you for choosing Hotel Velora. Please present a valid government photo ID (NID or Passport) during check-in.";
        public bool ShowHotelContact { get; set; } = true;
        public bool ShowGuestNid { get; set; } = true;
        public bool ShowPriceBreakdown { get; set; } = true;
        public bool ShowSpecialRequests { get; set; } = true;
        public bool ShowCancellationPolicy { get; set; } = true;
    }

    private static ConfirmationPrintTemplateDto CreateDefaultPrintTemplate() => new();

    private static bool TryNormalizePrintTemplate(
        ConfirmationPrintTemplateDto input,
        out ConfirmationPrintTemplateDto normalized,
        out string? errorMessage)
    {
        normalized = new ConfirmationPrintTemplateDto();
        errorMessage = null;

        var layout = (input.LayoutStyle ?? string.Empty).Trim().ToLowerInvariant();
        if (!AllowedTemplateLayouts.Contains(layout))
        {
            errorMessage = "LayoutStyle must be one of: editorial, compact, executive.";
            return false;
        }

        var accent = (input.AccentTone ?? string.Empty).Trim().ToLowerInvariant();
        if (!AllowedTemplateAccents.Contains(accent))
        {
            errorMessage = "AccentTone must be one of: slate, emerald, amber.";
            return false;
        }

        var title = (input.DocumentTitle ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(title))
        {
            errorMessage = "DocumentTitle is required.";
            return false;
        }

        if (title.Length > 120)
        {
            errorMessage = "DocumentTitle cannot exceed 120 characters.";
            return false;
        }

        var subnote = (input.HeaderSubnote ?? string.Empty).Trim();
        if (subnote.Length > 180)
        {
            errorMessage = "HeaderSubnote cannot exceed 180 characters.";
            return false;
        }

        var footer = (input.FooterMessage ?? string.Empty).Trim();
        if (footer.Length > 500)
        {
            errorMessage = "FooterMessage cannot exceed 500 characters.";
            return false;
        }

        normalized = new ConfirmationPrintTemplateDto
        {
            LayoutStyle = layout,
            DocumentTitle = title,
            HeaderSubnote = subnote,
            AccentTone = accent,
            FooterMessage = footer,
            ShowHotelContact = input.ShowHotelContact,
            ShowGuestNid = input.ShowGuestNid,
            ShowPriceBreakdown = input.ShowPriceBreakdown,
            ShowSpecialRequests = input.ShowSpecialRequests,
            ShowCancellationPolicy = input.ShowCancellationPolicy
        };
        return true;
    }

    private static object BuildPrintTemplatePayload(
        ConfirmationPrintTemplateDto template,
        bool isCustomized,
        DateTime? updatedAt,
        string? message = null) => new
    {
        layoutStyle = template.LayoutStyle,
        documentTitle = template.DocumentTitle,
        headerSubnote = template.HeaderSubnote,
        accentTone = template.AccentTone,
        footerMessage = template.FooterMessage,
        showHotelContact = template.ShowHotelContact,
        showGuestNid = template.ShowGuestNid,
        showPriceBreakdown = template.ShowPriceBreakdown,
        showSpecialRequests = template.ShowSpecialRequests,
        showCancellationPolicy = template.ShowCancellationPolicy,
        isCustomized,
        updatedAt,
        message
    };

    [HttpGet("confirmation-template")]
    [AllowAnonymous]
    public async Task<IActionResult> GetConfirmationPrintTemplate(CancellationToken cancellationToken)
    {
        var setting = await _context.SystemSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Key == ConfirmationPrintTemplateSettingKey, cancellationToken);

        if (setting is null || string.IsNullOrWhiteSpace(setting.Value))
        {
            return Ok(BuildPrintTemplatePayload(CreateDefaultPrintTemplate(), isCustomized: false, updatedAt: null));
        }

        try
        {
            var parsed = System.Text.Json.JsonSerializer.Deserialize<ConfirmationPrintTemplateDto>(
                setting.Value,
                TemplateJsonOptions);

            if (parsed is not null && TryNormalizePrintTemplate(parsed, out var normalized, out _))
            {
                return Ok(BuildPrintTemplatePayload(normalized, isCustomized: true, updatedAt: setting.UpdatedAt));
            }
        }
        catch (System.Text.Json.JsonException)
        {
            // Fallback cleanly to default template if stored JSON was corrupted
        }

        return Ok(BuildPrintTemplatePayload(CreateDefaultPrintTemplate(), isCustomized: false, updatedAt: setting.UpdatedAt));
    }

    [HttpPut("confirmation-template")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> UpdateConfirmationPrintTemplate(
        [FromBody] ConfirmationPrintTemplateDto? request,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return BadRequest(new { message = "Template configuration payload is required." });
        }

        if (!TryNormalizePrintTemplate(request, out var normalized, out var errorMessage))
        {
            return BadRequest(new { message = errorMessage ?? "Invalid confirmation print template configuration." });
        }

        var json = System.Text.Json.JsonSerializer.Serialize(normalized, TemplateJsonOptions);
        var now = DateTime.UtcNow;

        var existing = await _context.SystemSettings
            .FirstOrDefaultAsync(s => s.Key == ConfirmationPrintTemplateSettingKey, cancellationToken);

        if (existing is null)
        {
            _context.SystemSettings.Add(new SystemSetting
            {
                Key = ConfirmationPrintTemplateSettingKey,
                Value = json,
                UpdatedAt = now
            });
        }
        else
        {
            existing.Value = json;
            existing.UpdatedAt = now;
        }

        await _context.SaveChangesAsync(cancellationToken);

        await _auditService.LogAsync(
            action: "UpdateConfirmationPrintTemplate",
            category: "SystemSettings",
            entityName: "SystemSetting",
            entityId: ConfirmationPrintTemplateSettingKey,
            details: $"Updated booking confirmation print template (Layout: {normalized.LayoutStyle}, Accent: {normalized.AccentTone})",
            newValues: normalized
        );

        return Ok(BuildPrintTemplatePayload(
            normalized,
            isCustomized: true,
            updatedAt: now,
            message: "Confirmation print template updated successfully."
        ));
    }

    [HttpDelete("confirmation-template")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> ResetConfirmationPrintTemplate(CancellationToken cancellationToken)
    {
        var existing = await _context.SystemSettings
            .FirstOrDefaultAsync(s => s.Key == ConfirmationPrintTemplateSettingKey, cancellationToken);

        if (existing is not null)
        {
            _context.SystemSettings.Remove(existing);
            await _context.SaveChangesAsync(cancellationToken);
        }

        await _auditService.LogAsync(
            action: "ResetConfirmationPrintTemplate",
            category: "SystemSettings",
            entityName: "SystemSetting",
            entityId: ConfirmationPrintTemplateSettingKey,
            details: "Reset booking confirmation print template to default configuration."
        );

        return Ok(BuildPrintTemplatePayload(
            CreateDefaultPrintTemplate(),
            isCustomized: false,
            updatedAt: null,
            message: "Confirmation print template reset to default."
        ));
    }
}
