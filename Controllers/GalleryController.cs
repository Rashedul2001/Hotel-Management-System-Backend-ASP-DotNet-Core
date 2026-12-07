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
public class GalleryController(
    ApplicationDbContext context,
    ICloudinaryService cloudinaryService,
    IAuditService auditService) : ControllerBase
{
    private readonly ApplicationDbContext _context = context;
    private readonly ICloudinaryService _cloudinaryService = cloudinaryService;
    private readonly IAuditService _auditService = auditService;

    private static readonly HashSet<string> AllowedImageTypes =
    [
        "image/jpeg",
        "image/png",
        "image/webp"
    ];

    private static readonly string[] DefaultCategories =
    [
        "All",
        "Rooms",
        "Dining",
        "Wellness",
        "Exterior",
        "Experiences"
    ];

    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> GetAllImages(
        [FromQuery] string? category,
        CancellationToken cancellationToken)
    {
        var query = _context.GalleryImages.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(category) && !string.Equals(category, "all", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(g => g.Category.ToLower() == category.Trim().ToLower());
        }

        var images = await query
            .OrderBy(g => g.DisplayOrder)
            .ThenByDescending(g => g.CreatedAt)
            .Select(g => new
            {
                id = g.Id,
                title = g.Title,
                category = g.Category,
                description = g.Description ?? string.Empty,
                src = g.ImageUrl,
                imageUrl = g.ImageUrl,
                publicId = g.PublicId,
                featured = g.Featured,
                displayOrder = g.DisplayOrder,
                createdAt = g.CreatedAt
            })
            .ToListAsync(cancellationToken);

        return Ok(images);
    }

    [HttpGet("categories")]
    [AllowAnonymous]
    public async Task<IActionResult> GetCategories(CancellationToken cancellationToken)
    {
        var existingCategories = await _context.GalleryImages
            .AsNoTracking()
            .Select(g => g.Category)
            .Distinct()
            .ToListAsync(cancellationToken);

        var allCategories = new HashSet<string>(DefaultCategories, StringComparer.OrdinalIgnoreCase);
        foreach (var cat in existingCategories)
        {
            if (!string.IsNullOrWhiteSpace(cat))
            {
                allCategories.Add(cat.Trim());
            }
        }

        return Ok(allCategories);
    }

    [HttpGet("{id:int}")]
    [AllowAnonymous]
    public async Task<IActionResult> GetImageById(int id, CancellationToken cancellationToken)
    {
        var image = await _context.GalleryImages
            .AsNoTracking()
            .FirstOrDefaultAsync(g => g.Id == id, cancellationToken);

        if (image is null)
        {
            return NotFound(new { message = $"Gallery image with ID {id} not found." });
        }

        return Ok(new
        {
            id = image.Id,
            title = image.Title,
            category = image.Category,
            description = image.Description ?? string.Empty,
            src = image.ImageUrl,
            imageUrl = image.ImageUrl,
            publicId = image.PublicId,
            featured = image.Featured,
            displayOrder = image.DisplayOrder,
            createdAt = image.CreatedAt
        });
    }

    [HttpPost]
    [Authorize(Policy = "AdminOnly")]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> CreateImage(
        [FromForm] IFormFile? file,
        [FromForm] string? imageUrl,
        [FromForm] string title,
        [FromForm] string category,
        [FromForm] string? description,
        [FromForm] bool? featured,
        [FromForm] int? displayOrder,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return BadRequest(new { message = "Image title is required." });
        }

        if (string.IsNullOrWhiteSpace(category))
        {
            category = "Rooms";
        }

        string finalImageUrl;
        string? publicId = null;

        if (file is not null)
        {
            if (file.Length == 0)
            {
                return BadRequest(new { message = "Uploaded file is empty." });
            }

            if (file.Length > 15 * 1024 * 1024)
            {
                return BadRequest(new { message = "File size cannot exceed 15 MB." });
            }

            if (!AllowedImageTypes.Contains(file.ContentType.ToLowerInvariant()))
            {
                return BadRequest(new { message = "Invalid file type. Only JPEG, PNG, and WebP are allowed." });
            }

            await using var stream = file.OpenReadStream();
            var uploadResult = await _cloudinaryService.UploadGalleryImageAsync(stream, file.FileName, cancellationToken);
            finalImageUrl = uploadResult.SecureUrl;
            publicId = uploadResult.PublicId;
        }
        else if (!string.IsNullOrWhiteSpace(imageUrl))
        {
            finalImageUrl = imageUrl.Trim();
        }
        else
        {
            return BadRequest(new { message = "Please provide an image file or a valid image URL." });
        }

        var galleryImage = new GalleryImage
        {
            Title = title.Trim(),
            Category = category.Trim(),
            Description = description?.Trim(),
            ImageUrl = finalImageUrl,
            PublicId = publicId,
            Featured = featured ?? false,
            DisplayOrder = displayOrder ?? 0,
            CreatedAt = DateTime.UtcNow
        };

        _context.GalleryImages.Add(galleryImage);
        await _context.SaveChangesAsync(cancellationToken);

        await _auditService.LogAsync(
            action: "AddGalleryImage",
            category: "Gallery",
            entityName: "GalleryImage",
            entityId: galleryImage.Id.ToString(),
            details: $"Added gallery image '{galleryImage.Title}' ({galleryImage.Category})",
            newValues: new { galleryImage.Title, galleryImage.Category, galleryImage.ImageUrl, galleryImage.Featured }
        );

        return CreatedAtAction(nameof(GetImageById), new { id = galleryImage.Id }, new
        {
            id = galleryImage.Id,
            title = galleryImage.Title,
            category = galleryImage.Category,
            description = galleryImage.Description ?? string.Empty,
            src = galleryImage.ImageUrl,
            imageUrl = galleryImage.ImageUrl,
            publicId = galleryImage.PublicId,
            featured = galleryImage.Featured,
            displayOrder = galleryImage.DisplayOrder,
            createdAt = galleryImage.CreatedAt,
            message = "Gallery picture uploaded successfully."
        });
    }

    [HttpPut("{id:int}")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> UpdateImage(
        int id,
        [FromForm] IFormFile? file,
        [FromForm] string? imageUrl,
        [FromForm] string? title,
        [FromForm] string? category,
        [FromForm] string? description,
        [FromForm] bool? featured,
        [FromForm] int? displayOrder,
        CancellationToken cancellationToken)
    {
        var image = await _context.GalleryImages.FirstOrDefaultAsync(g => g.Id == id, cancellationToken);
        if (image is null)
        {
            return NotFound(new { message = $"Gallery image with ID {id} not found." });
        }

        if (!string.IsNullOrWhiteSpace(title))
        {
            image.Title = title.Trim();
        }

        if (!string.IsNullOrWhiteSpace(category))
        {
            image.Category = category.Trim();
        }

        if (description is not null)
        {
            image.Description = description.Trim();
        }

        if (featured.HasValue)
        {
            image.Featured = featured.Value;
        }

        if (displayOrder.HasValue)
        {
            image.DisplayOrder = displayOrder.Value;
        }

        string? oldPublicIdToDelete = null;

        if (file is not null)
        {
            if (file.Length == 0)
            {
                return BadRequest(new { message = "Uploaded file is empty." });
            }

            if (file.Length > 15 * 1024 * 1024)
            {
                return BadRequest(new { message = "File size cannot exceed 15 MB." });
            }

            if (!AllowedImageTypes.Contains(file.ContentType.ToLowerInvariant()))
            {
                return BadRequest(new { message = "Invalid file type. Only JPEG, PNG, and WebP are allowed." });
            }

            oldPublicIdToDelete = image.PublicId;
            await using var stream = file.OpenReadStream();
            var uploadResult = await _cloudinaryService.UploadGalleryImageAsync(stream, file.FileName, cancellationToken);
            image.ImageUrl = uploadResult.SecureUrl;
            image.PublicId = uploadResult.PublicId;
        }
        else if (!string.IsNullOrWhiteSpace(imageUrl))
        {
            oldPublicIdToDelete = image.PublicId;
            image.ImageUrl = imageUrl.Trim();
            image.PublicId = null;
        }

        await _context.SaveChangesAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(oldPublicIdToDelete))
        {
            try
            {
                await _cloudinaryService.DeleteImageAsync(oldPublicIdToDelete, cancellationToken);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[GalleryController] Failed to delete old Cloudinary image: {ex.Message}");
            }
        }

        await _auditService.LogAsync(
            action: "UpdateGalleryImage",
            category: "Gallery",
            entityName: "GalleryImage",
            entityId: image.Id.ToString(),
            details: $"Updated gallery image '{image.Title}' ({image.Category})",
            newValues: new { image.Title, image.Category, image.ImageUrl, image.Featured }
        );

        return Ok(new
        {
            id = image.Id,
            title = image.Title,
            category = image.Category,
            description = image.Description ?? string.Empty,
            src = image.ImageUrl,
            imageUrl = image.ImageUrl,
            publicId = image.PublicId,
            featured = image.Featured,
            displayOrder = image.DisplayOrder,
            createdAt = image.CreatedAt,
            message = "Gallery picture updated successfully."
        });
    }

    [HttpDelete("{id:int}")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> DeleteImage(int id, CancellationToken cancellationToken)
    {
        var image = await _context.GalleryImages.FirstOrDefaultAsync(g => g.Id == id, cancellationToken);
        if (image is null)
        {
            return NotFound(new { message = $"Gallery image with ID {id} not found." });
        }

        if (!string.IsNullOrWhiteSpace(image.PublicId))
        {
            try
            {
                await _cloudinaryService.DeleteImageAsync(image.PublicId, cancellationToken);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[GalleryController] Failed to delete image from Cloudinary: {ex.Message}");
            }
        }

        _context.GalleryImages.Remove(image);
        await _context.SaveChangesAsync(cancellationToken);

        await _auditService.LogAsync(
            action: "DeleteGalleryImage",
            category: "Gallery",
            entityName: "GalleryImage",
            entityId: id.ToString(),
            details: $"Deleted gallery image '{image.Title}' ({image.Category})",
            oldValues: new { image.Title, image.Category }
        );

        return Ok(new
        {
            id = image.Id,
            message = "Gallery picture deleted successfully."
        });
    }
}
