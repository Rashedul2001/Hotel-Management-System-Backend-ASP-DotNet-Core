using System.ComponentModel.DataAnnotations;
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
public class OffersController(
    ApplicationDbContext context,
    ICloudinaryService cloudinaryService,
    IAuditService auditService,
    IServiceScopeFactory scopeFactory,
    ILogger<OffersController> logger) : ControllerBase
{
    private readonly ApplicationDbContext _context = context;
    private readonly ICloudinaryService _cloudinaryService = cloudinaryService;
    private readonly IAuditService _auditService = auditService;
    private readonly IServiceScopeFactory _scopeFactory = scopeFactory;
    private readonly ILogger<OffersController> _logger = logger;

    private static readonly HashSet<string> AllowedImageTypes =
    [
        "image/jpeg",
        "image/png",
        "image/webp"
    ];

    private async Task CleanupExpiredOffersAsync(CancellationToken cancellationToken)
    {
        try
        {
            var now = DateTime.UtcNow;
            var expired = await _context.Offers
                .Where(o => o.ValidUntil != null && o.ValidUntil < now)
                .ToListAsync(cancellationToken);

            if (expired.Count > 0)
            {
                foreach (var exp in expired)
                {
                    if (!string.IsNullOrWhiteSpace(exp.ImagePublicId))
                    {
                        try { await _cloudinaryService.DeleteImageAsync(exp.ImagePublicId, cancellationToken); } catch { }
                    }
                }
                _context.Offers.RemoveRange(expired);
                await _context.SaveChangesAsync(cancellationToken);
            }
        }
        catch
        {
            // Ignore background cleanup errors
        }
    }

    [HttpGet]
    [AllowAnonymous]
    public async Task<ActionResult<List<OfferDto>>> GetActiveOffers(CancellationToken cancellationToken)
    {
        await CleanupExpiredOffersAsync(cancellationToken);

        var now = DateTime.UtcNow;
        var offers = await _context.Offers
            .AsNoTracking()
            .Include(o => o.Room)
            .Where(o => o.IsActive && (o.ValidUntil == null || o.ValidUntil >= now))
            .OrderBy(o => o.Id)
            .Select(o => new OfferDto
            {
                Id = o.Id,
                Title = o.Title,
                Description = o.Description,
                Discount = o.Discount,
                Code = o.Code,
                DiscountPercentage = o.DiscountPercentage,
                RoomId = o.RoomId,
                RoomName = o.Room != null ? o.Room.Name : null,
                Category = o.Category,
                ImageUrl = o.ImageUrl,
                ImagePublicId = o.ImagePublicId,
                IsActive = o.IsActive,
                StartDate = o.StartDate,
                ValidUntil = o.ValidUntil,
                CreatedAt = o.CreatedAt
            })
            .ToListAsync(cancellationToken);

        return Ok(offers);
    }

    [HttpGet("all")]
    [Authorize(Policy = "StaffAccess")]
    public async Task<ActionResult<List<OfferDto>>> GetAllOffers(CancellationToken cancellationToken)
    {
        await CleanupExpiredOffersAsync(cancellationToken);

        var offers = await _context.Offers
            .AsNoTracking()
            .Include(o => o.Room)
            .OrderByDescending(o => o.CreatedAt)
            .Select(o => new OfferDto
            {
                Id = o.Id,
                Title = o.Title,
                Description = o.Description,
                Discount = o.Discount,
                Code = o.Code,
                DiscountPercentage = o.DiscountPercentage,
                RoomId = o.RoomId,
                RoomName = o.Room != null ? o.Room.Name : null,
                Category = o.Category,
                ImageUrl = o.ImageUrl,
                ImagePublicId = o.ImagePublicId,
                IsActive = o.IsActive,
                StartDate = o.StartDate,
                ValidUntil = o.ValidUntil,
                CreatedAt = o.CreatedAt
            })
            .ToListAsync(cancellationToken);

        return Ok(offers);
    }

    [HttpGet("{id:int}")]
    [AllowAnonymous]
    public async Task<ActionResult<OfferDto>> GetOfferById(int id, CancellationToken cancellationToken)
    {
        await CleanupExpiredOffersAsync(cancellationToken);

        var o = await _context.Offers
            .AsNoTracking()
            .Include(x => x.Room)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

        if (o is null)
        {
            return NotFound(new { message = "Offer not found or expired." });
        }

        return Ok(new OfferDto
        {
            Id = o.Id,
            Title = o.Title,
            Description = o.Description,
            Discount = o.Discount,
            Code = o.Code,
            DiscountPercentage = o.DiscountPercentage,
            RoomId = o.RoomId,
            RoomName = o.Room?.Name,
            Category = o.Category,
            ImageUrl = o.ImageUrl,
            ImagePublicId = o.ImagePublicId,
            IsActive = o.IsActive,
            StartDate = o.StartDate,
            ValidUntil = o.ValidUntil,
            CreatedAt = o.CreatedAt
        });
    }

    [HttpPost]
    [Authorize(Policy = "StaffAccess")]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<OfferDto>> CreateOffer(
        [FromForm] CreateOfferRequest req,
        CancellationToken cancellationToken)
    {
        var title = req.Title?.Trim();
        if (string.IsNullOrWhiteSpace(title))
        {
            return BadRequest(new { message = "Offer title is required." });
        }

        var percentage = req.DiscountPercentage ?? 10;
        if (percentage < 1 || percentage > 90)
        {
            return BadRequest(new { message = "Discount percentage must be between 1% and 90%." });
        }

        string imageUrl = req.ImageUrl?.Trim() ?? string.Empty;
        string? publicId = null;

        if (req.ImageFile is not null && req.ImageFile.Length > 0)
        {
            if (!AllowedImageTypes.Contains(req.ImageFile.ContentType.ToLowerInvariant()))
            {
                return BadRequest(new { message = "Invalid image type. Allowed: JPEG, PNG, WebP." });
            }

            await using var stream = req.ImageFile.OpenReadStream();
            var uploadResult = await _cloudinaryService.UploadOfferImageAsync(stream, req.ImageFile.FileName, cancellationToken);
            imageUrl = uploadResult.SecureUrl;
            publicId = uploadResult.PublicId;
        }

        if (string.IsNullOrWhiteSpace(imageUrl))
        {
            imageUrl = "https://images.unsplash.com/photo-1582719478250-c89cae4dc85b?auto=format&fit=crop&w=1200&q=80";
        }

        var offer = new Offer
        {
            Title = title,
            Description = req.Description?.Trim() ?? string.Empty,
            Discount = $"{percentage}% OFF",
            Code = req.Code?.Trim(),
            DiscountPercentage = percentage,
            RoomId = req.RoomId,
            Category = req.Category?.Trim(),
            ImageUrl = imageUrl,
            ImagePublicId = publicId,
            IsActive = req.IsActive,
            StartDate = req.StartDate,
            ValidUntil = req.ValidUntil,
            CreatedAt = DateTime.UtcNow
        };

        _context.Offers.Add(offer);
        await _context.SaveChangesAsync(cancellationToken);

        string? roomName = null;
        if (offer.RoomId.HasValue)
        {
            roomName = await _context.Rooms
                .Where(r => r.Id == offer.RoomId.Value)
                .Select(r => r.Name)
                .FirstOrDefaultAsync(cancellationToken);
        }

        await _auditService.LogAsync(
            action: "CreateOffer",
            category: "Marketing",
            entityName: "Offer",
            entityId: offer.Id.ToString(),
            details: $"Created promotional offer '{offer.Title}' ({offer.DiscountPercentage}% off)",
            newValues: new { offer.Title, offer.DiscountPercentage, offer.Category, offer.RoomId, offer.ValidUntil }
        );

        if (offer.IsActive)
        {
            var createdOfferSnapshot = new Offer
            {
                Id = offer.Id,
                Title = offer.Title,
                Description = offer.Description,
                Discount = offer.Discount,
                Code = offer.Code,
                DiscountPercentage = offer.DiscountPercentage,
                RoomId = offer.RoomId,
                Category = offer.Category,
                ImageUrl = offer.ImageUrl,
                IsActive = offer.IsActive,
                StartDate = offer.StartDate,
                ValidUntil = offer.ValidUntil,
                CreatedAt = offer.CreatedAt
            };
            var capturedRoomName = roomName;

            _ = Task.Run(async () =>
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var dispatcher = scope.ServiceProvider.GetRequiredService<INotificationDispatcher>();
                    await dispatcher.BroadcastOfferToGuestsAsync(createdOfferSnapshot, capturedRoomName, CancellationToken.None);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Background offer broadcast failed for offer {OfferId}", createdOfferSnapshot.Id);
                }
            });
        }

        return CreatedAtAction(nameof(GetOfferById), new { id = offer.Id }, new OfferDto
        {
            Id = offer.Id,
            Title = offer.Title,
            Description = offer.Description,
            Discount = offer.Discount,
            Code = offer.Code,
            DiscountPercentage = offer.DiscountPercentage,
            RoomId = offer.RoomId,
            RoomName = roomName,
            Category = offer.Category,
            ImageUrl = offer.ImageUrl,
            ImagePublicId = offer.ImagePublicId,
            IsActive = offer.IsActive,
            StartDate = offer.StartDate,
            ValidUntil = offer.ValidUntil,
            CreatedAt = offer.CreatedAt
        });
    }

    [HttpPut("{id:int}")]
    [Authorize(Policy = "StaffAccess")]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<OfferDto>> UpdateOffer(
        int id,
        [FromForm] UpdateOfferRequest req,
        CancellationToken cancellationToken)
    {
        var offer = await _context.Offers.FirstOrDefaultAsync(o => o.Id == id, cancellationToken);
        if (offer is null)
        {
            return NotFound(new { message = "Offer not found." });
        }

        var title = req.Title?.Trim();
        if (string.IsNullOrWhiteSpace(title))
        {
            return BadRequest(new { message = "Offer title is required." });
        }

        var percentage = req.DiscountPercentage ?? offer.DiscountPercentage ?? 10;
        if (percentage < 1 || percentage > 90)
        {
            return BadRequest(new { message = "Discount percentage must be between 1% and 90%." });
        }

        if (req.ImageFile is not null && req.ImageFile.Length > 0)
        {
            if (!AllowedImageTypes.Contains(req.ImageFile.ContentType.ToLowerInvariant()))
            {
                return BadRequest(new { message = "Invalid image type. Allowed: JPEG, PNG, WebP." });
            }

            if (!string.IsNullOrWhiteSpace(offer.ImagePublicId))
            {
                try { await _cloudinaryService.DeleteImageAsync(offer.ImagePublicId, cancellationToken); } catch { }
            }

            await using var stream = req.ImageFile.OpenReadStream();
            var uploadResult = await _cloudinaryService.UploadOfferImageAsync(stream, req.ImageFile.FileName, cancellationToken);
            offer.ImageUrl = uploadResult.SecureUrl;
            offer.ImagePublicId = uploadResult.PublicId;
        }
        else if (!string.IsNullOrWhiteSpace(req.ImageUrl))
        {
            offer.ImageUrl = req.ImageUrl.Trim();
        }

        offer.Title = title;
        offer.Description = req.Description?.Trim() ?? string.Empty;
        offer.Discount = $"{percentage}% OFF";
        offer.Code = req.Code?.Trim();
        offer.DiscountPercentage = percentage;
        offer.RoomId = req.RoomId;
        offer.Category = req.Category?.Trim();
        offer.IsActive = req.IsActive;
        offer.StartDate = req.StartDate;
        offer.ValidUntil = req.ValidUntil;

        await _context.SaveChangesAsync(cancellationToken);

        string? roomName = null;
        if (offer.RoomId.HasValue)
        {
            roomName = await _context.Rooms
                .Where(r => r.Id == offer.RoomId.Value)
                .Select(r => r.Name)
                .FirstOrDefaultAsync(cancellationToken);
        }

        await _auditService.LogAsync(
            action: "UpdateOffer",
            category: "Marketing",
            entityName: "Offer",
            entityId: offer.Id.ToString(),
            details: $"Updated offer '{offer.Title}'",
            newValues: new { offer.Title, offer.DiscountPercentage, offer.Category, offer.RoomId, offer.ValidUntil }
        );

        return Ok(new OfferDto
        {
            Id = offer.Id,
            Title = offer.Title,
            Description = offer.Description,
            Discount = offer.Discount,
            Code = offer.Code,
            DiscountPercentage = offer.DiscountPercentage,
            RoomId = offer.RoomId,
            RoomName = roomName,
            Category = offer.Category,
            ImageUrl = offer.ImageUrl,
            ImagePublicId = offer.ImagePublicId,
            IsActive = offer.IsActive,
            StartDate = offer.StartDate,
            ValidUntil = offer.ValidUntil,
            CreatedAt = offer.CreatedAt
        });
    }

    [HttpPatch("{id:int}/status")]
    [Authorize(Policy = "StaffAccess")]
    public async Task<IActionResult> ToggleStatus(int id, [FromBody] ToggleStatusRequest req, CancellationToken cancellationToken)
    {
        var offer = await _context.Offers.FirstOrDefaultAsync(o => o.Id == id, cancellationToken);
        if (offer is null)
        {
            return NotFound(new { message = "Offer not found." });
        }

        offer.IsActive = req.IsActive ?? !offer.IsActive;
        await _context.SaveChangesAsync(cancellationToken);

        await _auditService.LogAsync(
            action: "ToggleOfferStatus",
            category: "Marketing",
            entityName: "Offer",
            entityId: offer.Id.ToString(),
            details: $"{(offer.IsActive ? "Activated" : "Deactivated")} offer '{offer.Title}'",
            newValues: new { IsActive = offer.IsActive }
        );

        return Ok(new { id = offer.Id, isActive = offer.IsActive });
    }

    public class ToggleStatusRequest
    {
        public bool? IsActive { get; set; }
    }

    [HttpDelete("{id:int}")]
    [Authorize(Policy = "StaffAccess")]
    public async Task<IActionResult> DeleteOffer(int id, CancellationToken cancellationToken)
    {
        var offer = await _context.Offers.FirstOrDefaultAsync(o => o.Id == id, cancellationToken);
        if (offer is null)
        {
            return NotFound(new { message = "Offer not found." });
        }

        if (!string.IsNullOrWhiteSpace(offer.ImagePublicId))
        {
            try { await _cloudinaryService.DeleteImageAsync(offer.ImagePublicId, cancellationToken); } catch { }
        }

        _context.Offers.Remove(offer);
        await _context.SaveChangesAsync(cancellationToken);

        await _auditService.LogAsync(
            action: "DeleteOffer",
            category: "Marketing",
            entityName: "Offer",
            entityId: id.ToString(),
            details: $"Deleted offer '{offer.Title}'",
            oldValues: new { offer.Title, offer.DiscountPercentage }
        );

        return NoContent();
    }
}

public sealed class CreateOfferRequest
{
    [Required]
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? Code { get; set; }
    public int? DiscountPercentage { get; set; }
    public Guid? RoomId { get; set; }
    public string? Category { get; set; }
    public IFormFile? ImageFile { get; set; }
    public string? ImageUrl { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime? StartDate { get; set; }
    public DateTime? ValidUntil { get; set; }
}

public sealed class UpdateOfferRequest
{
    [Required]
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? Code { get; set; }
    public int? DiscountPercentage { get; set; }
    public Guid? RoomId { get; set; }
    public string? Category { get; set; }
    public IFormFile? ImageFile { get; set; }
    public string? ImageUrl { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime? StartDate { get; set; }
    public DateTime? ValidUntil { get; set; }
}

public sealed class OfferDto
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Discount { get; set; } = string.Empty;
    public string? Code { get; set; }
    public int? DiscountPercentage { get; set; }
    public Guid? RoomId { get; set; }
    public string? RoomName { get; set; }
    public string? Category { get; set; }
    public string ImageUrl { get; set; } = string.Empty;
    public string? ImagePublicId { get; set; }
    public bool IsActive { get; set; }
    public DateTime? StartDate { get; set; }
    public DateTime? ValidUntil { get; set; }
    public DateTime CreatedAt { get; set; }
}
