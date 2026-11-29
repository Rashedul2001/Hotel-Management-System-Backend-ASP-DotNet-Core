using Hotel_Management_System_Backend_dotNet.Common.Time;
using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Controllers;

[Route("api/[controller]")]
[ApiController]
[Authorize]
public class SettingsController(
    ApplicationDbContext context,
    ICloudinaryService cloudinaryService,
    IAuditService auditService) : ControllerBase
{
    private readonly ApplicationDbContext _context = context;
    private readonly ICloudinaryService _cloudinaryService = cloudinaryService;
    private readonly IAuditService _auditService = auditService;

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
        var settings = await _context.SystemSettings
            .AsNoTracking()
            .Where(s => s.Key.StartsWith("Hotel_"))
            .ToDictionaryAsync(s => s.Key, s => s.Value, cancellationToken);

        return Ok(new
        {
            hotelName = settings.GetValueOrDefault("Hotel_Name", "Hotel Velora"),
            tagline = settings.GetValueOrDefault("Hotel_Tagline", "Luxury Sanctuary & Unrivaled Hospitality"),
            address = settings.GetValueOrDefault("Hotel_Address", "Sobujbag, Savar Bus Stand, Savar, Dhaka, Bangladesh"),
            phone = settings.GetValueOrDefault("Hotel_Phone", "+880 1700-000000"),
            email = settings.GetValueOrDefault("Hotel_Email", "concierge@hotelvelora.com"),
            checkInTime = BdTimeHelper.NormalizeToBdAmPm(settings.GetValueOrDefault("Hotel_CheckInTime", "2:00 PM"), "2:00 PM"),
            checkOutTime = BdTimeHelper.NormalizeToBdAmPm(settings.GetValueOrDefault("Hotel_CheckOutTime", "12:00 PM"), "12:00 PM"),
            currency = settings.GetValueOrDefault("Hotel_Currency", "BDT")
        });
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

        await _context.SaveChangesAsync(cancellationToken);

        await _auditService.LogAsync(
            action: "UpdateHotelInfo",
            category: "SystemSettings",
            entityName: "SystemSetting",
            entityId: "HotelInfo",
            details: $"Updated hotel basic profile and settings (Name: {req.HotelName}, Phone: {req.Phone})"
        );

        return Ok(new { message = "Hotel information updated successfully." });
    }
}
