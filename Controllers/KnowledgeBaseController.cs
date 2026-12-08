using System.Security.Claims;
using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.DTOs.Knowledge;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Controllers;

[Route("api/knowledge")]
[ApiController]
[Authorize]
public class KnowledgeBaseController(
    ApplicationDbContext context,
    IAuditService auditService) : ControllerBase
{
    private static readonly HashSet<string> AllowedTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "Faq", "Terms", "Privacy", "Policy"
    };

    private static readonly HashSet<string> AllowedAudiences = new(StringComparer.OrdinalIgnoreCase)
    {
        "Public", "Staff"
    };

    private readonly ApplicationDbContext _context = context;
    private readonly IAuditService _auditService = auditService;

    [HttpGet("public")]
    [AllowAnonymous]
    public async Task<ActionResult<IEnumerable<KnowledgeEntryDto>>> GetPublicEntries(
        [FromQuery] string? entryType,
        [FromQuery] string? category,
        [FromQuery] string? search,
        CancellationToken cancellationToken)
    {
        var query = _context.HotelKnowledgeEntries
            .AsNoTracking()
            .Where(k => k.IsPublished && k.Audience == "Public");

        if (!string.IsNullOrWhiteSpace(entryType))
        {
            var normalizedType = NormalizeEntryType(entryType);
            if (normalizedType is not null)
            {
                query = query.Where(k => k.EntryType == normalizedType);
            }
        }

        if (!string.IsNullOrWhiteSpace(category) && !string.Equals(category, "All", StringComparison.OrdinalIgnoreCase))
        {
            var trimmedCategory = category.Trim();
            query = query.Where(k => k.Category.ToLower() == trimmedCategory.ToLower());
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var q = search.Trim().ToLower();
            query = query.Where(k =>
                k.Title.ToLower().Contains(q) ||
                k.Content.ToLower().Contains(q) ||
                k.Category.ToLower().Contains(q));
        }

        var items = await query
            .OrderBy(k => k.DisplayOrder)
            .ThenBy(k => k.Id)
            .Select(k => ToDto(k))
            .ToListAsync(cancellationToken);

        return Ok(items);
    }

    [HttpGet("staff-sops")]
    [Authorize(Policy = "StaffAccess")]
    public async Task<ActionResult<IEnumerable<KnowledgeEntryDto>>> GetStaffSops(CancellationToken cancellationToken)
    {
        var items = await _context.HotelKnowledgeEntries
            .AsNoTracking()
            .Where(k => k.IsPublished)
            .OrderBy(k => k.EntryType)
            .ThenBy(k => k.DisplayOrder)
            .ThenBy(k => k.Id)
            .Select(k => ToDto(k))
            .ToListAsync(cancellationToken);

        return Ok(items);
    }

    [HttpGet]
    [Authorize(Policy = "AdminOnly")]
    public async Task<ActionResult<IEnumerable<KnowledgeEntryDto>>> GetAllEntries(
        [FromQuery] string? entryType,
        [FromQuery] string? audience,
        CancellationToken cancellationToken)
    {
        var query = _context.HotelKnowledgeEntries.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(entryType) && !string.Equals(entryType, "All", StringComparison.OrdinalIgnoreCase))
        {
            var normalizedType = NormalizeEntryType(entryType);
            if (normalizedType is not null)
            {
                query = query.Where(k => k.EntryType == normalizedType);
            }
        }

        if (!string.IsNullOrWhiteSpace(audience) && !string.Equals(audience, "All", StringComparison.OrdinalIgnoreCase))
        {
            var normalizedAudience = NormalizeAudience(audience);
            if (normalizedAudience is not null)
            {
                query = query.Where(k => k.Audience == normalizedAudience);
            }
        }

        var items = await query
            .OrderBy(k => k.EntryType)
            .ThenBy(k => k.DisplayOrder)
            .ThenBy(k => k.Id)
            .Select(k => ToDto(k))
            .ToListAsync(cancellationToken);

        return Ok(items);
    }

    [HttpPost]
    [Authorize(Policy = "AdminOnly")]
    public async Task<ActionResult<KnowledgeEntryDto>> CreateEntry(
        [FromBody] UpsertKnowledgeEntryDto request,
        CancellationToken cancellationToken)
    {
        var validationError = ValidateRequest(request, out var normalizedType, out var normalizedAudience);
        if (validationError is not null)
        {
            return BadRequest(new { message = validationError });
        }

        var now = DateTime.UtcNow;
        var entry = new HotelKnowledgeEntry
        {
            EntryType = normalizedType,
            Category = request.Category.Trim(),
            Title = request.Title.Trim(),
            Content = request.Content.Trim(),
            Summary = string.IsNullOrWhiteSpace(request.Summary) ? null : request.Summary.Trim(),
            Audience = normalizedAudience,
            DisplayOrder = request.DisplayOrder,
            IsPublished = request.IsPublished,
            UpdatedByUserId = User.FindFirstValue(ClaimTypes.NameIdentifier),
            CreatedAt = now,
            UpdatedAt = now
        };

        _context.HotelKnowledgeEntries.Add(entry);
        await _context.SaveChangesAsync(cancellationToken);

        await _auditService.LogAsync(
            action: "CreateKnowledgeEntry",
            category: "SystemSettings",
            entityName: "HotelKnowledgeEntry",
            entityId: entry.Id.ToString(),
            details: $"Created {entry.EntryType} entry '{entry.Title}' ({entry.Audience})",
            newValues: ToDto(entry)
        );

        return CreatedAtAction(nameof(GetAllEntries), new { id = entry.Id }, ToDto(entry));
    }

    [HttpPut("{id:int}")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<ActionResult<KnowledgeEntryDto>> UpdateEntry(
        int id,
        [FromBody] UpsertKnowledgeEntryDto request,
        CancellationToken cancellationToken)
    {
        var entry = await _context.HotelKnowledgeEntries.FirstOrDefaultAsync(k => k.Id == id, cancellationToken);
        if (entry is null)
        {
            return NotFound(new { message = "Knowledge base entry not found." });
        }

        var validationError = ValidateRequest(request, out var normalizedType, out var normalizedAudience);
        if (validationError is not null)
        {
            return BadRequest(new { message = validationError });
        }

        var oldValues = ToDto(entry);

        entry.EntryType = normalizedType;
        entry.Category = request.Category.Trim();
        entry.Title = request.Title.Trim();
        entry.Content = request.Content.Trim();
        entry.Summary = string.IsNullOrWhiteSpace(request.Summary) ? null : request.Summary.Trim();
        entry.Audience = normalizedAudience;
        entry.DisplayOrder = request.DisplayOrder;
        entry.IsPublished = request.IsPublished;
        entry.UpdatedByUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        entry.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync(cancellationToken);

        await _auditService.LogAsync(
            action: "UpdateKnowledgeEntry",
            category: "SystemSettings",
            entityName: "HotelKnowledgeEntry",
            entityId: entry.Id.ToString(),
            details: $"Updated {entry.EntryType} entry '{entry.Title}'",
            oldValues: oldValues,
            newValues: ToDto(entry)
        );

        return Ok(ToDto(entry));
    }

    [HttpPatch("{id:int}/publish")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<ActionResult<KnowledgeEntryDto>> TogglePublish(
        int id,
        [FromBody] TogglePublishKnowledgeDto request,
        CancellationToken cancellationToken)
    {
        var entry = await _context.HotelKnowledgeEntries.FirstOrDefaultAsync(k => k.Id == id, cancellationToken);
        if (entry is null)
        {
            return NotFound(new { message = "Knowledge base entry not found." });
        }

        entry.IsPublished = request.IsPublished;
        entry.UpdatedByUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        entry.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync(cancellationToken);

        await _auditService.LogAsync(
            action: "ToggleKnowledgeEntryPublish",
            category: "SystemSettings",
            entityName: "HotelKnowledgeEntry",
            entityId: entry.Id.ToString(),
            details: $"{(entry.IsPublished ? "Published" : "Unpublished")} {entry.EntryType} entry '{entry.Title}'"
        );

        return Ok(ToDto(entry));
    }

    [HttpDelete("{id:int}")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> DeleteEntry(int id, CancellationToken cancellationToken)
    {
        var entry = await _context.HotelKnowledgeEntries.FirstOrDefaultAsync(k => k.Id == id, cancellationToken);
        if (entry is null)
        {
            return NotFound(new { message = "Knowledge base entry not found." });
        }

        var oldValues = ToDto(entry);
        _context.HotelKnowledgeEntries.Remove(entry);
        await _context.SaveChangesAsync(cancellationToken);

        await _auditService.LogAsync(
            action: "DeleteKnowledgeEntry",
            category: "SystemSettings",
            entityName: "HotelKnowledgeEntry",
            entityId: id.ToString(),
            details: $"Deleted {entry.EntryType} entry '{entry.Title}'",
            oldValues: oldValues
        );

        return Ok(new { message = "Knowledge base entry deleted successfully." });
    }

    private static string? ValidateRequest(
        UpsertKnowledgeEntryDto request,
        out string normalizedType,
        out string normalizedAudience)
    {
        normalizedType = NormalizeEntryType(request.EntryType) ?? string.Empty;
        normalizedAudience = NormalizeAudience(request.Audience) ?? string.Empty;

        if (string.IsNullOrEmpty(normalizedType))
        {
            return "Entry type must be one of: Faq, Terms, Privacy, Policy.";
        }
        if (string.IsNullOrEmpty(normalizedAudience))
        {
            return "Audience must be Public or Staff.";
        }
        if (string.IsNullOrWhiteSpace(request.Category))
        {
            return "Category is required.";
        }
        if (string.IsNullOrWhiteSpace(request.Title))
        {
            return "Title / Question is required.";
        }
        if (string.IsNullOrWhiteSpace(request.Content))
        {
            return "Content / Answer is required.";
        }

        return null;
    }

    private static string? NormalizeEntryType(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        return AllowedTypes.FirstOrDefault(t => string.Equals(t, raw.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    private static string? NormalizeAudience(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "Public";
        return AllowedAudiences.FirstOrDefault(a => string.Equals(a, raw.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    private static KnowledgeEntryDto ToDto(HotelKnowledgeEntry k) => new()
    {
        Id = k.Id,
        EntryType = k.EntryType,
        Category = k.Category,
        Title = k.Title,
        Content = k.Content,
        Summary = k.Summary,
        Audience = k.Audience,
        DisplayOrder = k.DisplayOrder,
        IsPublished = k.IsPublished,
        UpdatedAt = k.UpdatedAt
    };
}
