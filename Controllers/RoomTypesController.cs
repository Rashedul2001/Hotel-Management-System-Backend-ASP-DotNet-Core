using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Entities.Authorization;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Controllers;

[ApiController]
[Route("api/room-types")]
[Authorize]
public class RoomTypesController(
    ApplicationDbContext context,
    IAuditService auditService) : ControllerBase
{
    private readonly ApplicationDbContext _context = context;
    private readonly IAuditService _auditService = auditService;

    public record RoomTypeDto(
        int Id,
        string Name,
        string? Description,
        int BasePrice,
        int DefaultCapacity,
        string? ImageUrl,
        DateTime CreatedAt,
        int RoomsCount,
        int AvailableRoomsCount,
        int MinPrice,
        int MaxPrice,
        int AvgPrice
    );

    public record CreateOrUpdateRoomTypeDto(
        string Name,
        string? Description,
        int BasePrice,
        int DefaultCapacity,
        string? ImageUrl
    );

    [HttpGet]
    [AllowAnonymous]
    public async Task<ActionResult<List<RoomTypeDto>>> GetRoomTypes(CancellationToken cancellationToken)
    {
        var types = await _context.RoomTypes
            .AsNoTracking()
            .OrderBy(rt => rt.BasePrice)
            .ToListAsync(cancellationToken);

        var rooms = await _context.Rooms
            .AsNoTracking()
            .Select(r => new { r.Category, r.Status, r.Price })
            .ToListAsync(cancellationToken);

        var result = types.Select(t =>
        {
            var matching = rooms.Where(r => string.Equals(r.Category, t.Name, StringComparison.OrdinalIgnoreCase)).ToList();
            var prices = matching.Select(m => m.Price).ToList();
            var minPrice = prices.Count > 0 ? prices.Min() : t.BasePrice;
            var maxPrice = prices.Count > 0 ? prices.Max() : t.BasePrice;
            var avgPrice = prices.Count > 0 ? (int)Math.Round(prices.Average()) : t.BasePrice;

            return new RoomTypeDto(
                t.Id,
                t.Name,
                t.Description,
                t.BasePrice,
                t.DefaultCapacity,
                t.ImageUrl,
                t.CreatedAt,
                matching.Count,
                matching.Count(m => m.Status == "Available"),
                minPrice,
                maxPrice,
                avgPrice
            );
        }).ToList();

        return Ok(result);
    }

    [HttpGet("{id:int}")]
    [AllowAnonymous]
    public async Task<ActionResult<RoomTypeDto>> GetRoomTypeById(int id, CancellationToken cancellationToken)
    {
        var t = await _context.RoomTypes
            .AsNoTracking()
            .FirstOrDefaultAsync(rt => rt.Id == id, cancellationToken);

        if (t is null)
        {
            return NotFound(new { message = "Room type not found." });
        }

        var matching = await _context.Rooms
            .AsNoTracking()
            .Where(r => r.Category.ToLower() == t.Name.ToLower())
            .Select(r => new { r.Status, r.Price })
            .ToListAsync(cancellationToken);

        var prices = matching.Select(m => m.Price).ToList();
        var minPrice = prices.Count > 0 ? prices.Min() : t.BasePrice;
        var maxPrice = prices.Count > 0 ? prices.Max() : t.BasePrice;
        var avgPrice = prices.Count > 0 ? (int)Math.Round(prices.Average()) : t.BasePrice;

        return Ok(new RoomTypeDto(
            t.Id,
            t.Name,
            t.Description,
            t.BasePrice,
            t.DefaultCapacity,
            t.ImageUrl,
            t.CreatedAt,
            matching.Count,
            matching.Count(m => m.Status == "Available"),
            minPrice,
            maxPrice,
            avgPrice
        ));
    }

    [HttpPost]
    [Authorize(Policy = "StaffAccess")]
    public async Task<ActionResult<RoomTypeDto>> CreateRoomType(
        [FromBody] CreateOrUpdateRoomTypeDto dto,
        CancellationToken cancellationToken)
    {
        var trimmedName = dto.Name?.Trim();
        if (string.IsNullOrWhiteSpace(trimmedName))
        {
            return BadRequest(new { message = "Room type name is required." });
        }

        var exists = await _context.RoomTypes
            .AnyAsync(rt => rt.Name.ToLower() == trimmedName.ToLower(), cancellationToken);

        if (exists)
        {
            return Conflict(new { message = $"Room type '{trimmedName}' already exists." });
        }

        var roomType = new RoomType
        {
            Name = trimmedName,
            Description = dto.Description?.Trim(),
            BasePrice = Math.Max(0, dto.BasePrice),
            DefaultCapacity = Math.Max(1, dto.DefaultCapacity),
            ImageUrl = dto.ImageUrl?.Trim(),
            CreatedAt = DateTime.UtcNow
        };

        _context.RoomTypes.Add(roomType);
        await _context.SaveChangesAsync(cancellationToken);

        await _auditService.LogAsync(
            action: "CreateRoomType",
            category: "Rooms",
            entityName: "RoomType",
            entityId: roomType.Id.ToString(),
            details: $"Created room type '{roomType.Name}' with base price ৳{roomType.BasePrice:N0}",
            newValues: new { roomType.Name, roomType.BasePrice, roomType.DefaultCapacity }
        );

        return CreatedAtAction(nameof(GetRoomTypeById), new { id = roomType.Id }, new RoomTypeDto(
            roomType.Id,
            roomType.Name,
            roomType.Description,
            roomType.BasePrice,
            roomType.DefaultCapacity,
            roomType.ImageUrl,
            roomType.CreatedAt,
            0,
            0,
            roomType.BasePrice,
            roomType.BasePrice,
            roomType.BasePrice
        ));
    }

    [HttpPut("{id:int}")]
    [Authorize(Policy = "StaffAccess")]
    public async Task<ActionResult<RoomTypeDto>> UpdateRoomType(
        int id,
        [FromBody] CreateOrUpdateRoomTypeDto dto,
        CancellationToken cancellationToken)
    {
        var roomType = await _context.RoomTypes
            .FirstOrDefaultAsync(rt => rt.Id == id, cancellationToken);

        if (roomType is null)
        {
            return NotFound(new { message = "Room type not found." });
        }

        var trimmedName = dto.Name?.Trim();
        if (string.IsNullOrWhiteSpace(trimmedName))
        {
            return BadRequest(new { message = "Room type name is required." });
        }

        var nameConflict = await _context.RoomTypes
            .AnyAsync(rt => rt.Id != id && rt.Name.ToLower() == trimmedName.ToLower(), cancellationToken);

        if (nameConflict)
        {
            return Conflict(new { message = $"Another room type with name '{trimmedName}' already exists." });
        }

        var oldName = roomType.Name;
        roomType.Name = trimmedName;
        roomType.Description = dto.Description?.Trim();
        roomType.BasePrice = Math.Max(0, dto.BasePrice);
        roomType.DefaultCapacity = Math.Max(1, dto.DefaultCapacity);
        if (!string.IsNullOrWhiteSpace(dto.ImageUrl))
        {
            roomType.ImageUrl = dto.ImageUrl.Trim();
        }

        // If category name changed, update all existing rooms that have this category
        if (!string.Equals(oldName, trimmedName, StringComparison.OrdinalIgnoreCase))
        {
            var assignedRooms = await _context.Rooms
                .Where(r => r.Category.ToLower() == oldName.ToLower())
                .ToListAsync(cancellationToken);

            foreach (var r in assignedRooms)
            {
                r.Category = trimmedName;
            }
        }

        await _context.SaveChangesAsync(cancellationToken);

        await _auditService.LogAsync(
            action: "UpdateRoomType",
            category: "Rooms",
            entityName: "RoomType",
            entityId: id.ToString(),
            details: $"Updated room type '{roomType.Name}' (Base Price: ৳{roomType.BasePrice:N0})",
            newValues: new { roomType.Name, roomType.BasePrice, roomType.DefaultCapacity }
        );

        var matching = await _context.Rooms
            .AsNoTracking()
            .Where(r => r.Category.ToLower() == trimmedName.ToLower())
            .Select(r => new { r.Status, r.Price })
            .ToListAsync(cancellationToken);

        var prices = matching.Select(m => m.Price).ToList();
        var minPrice = prices.Count > 0 ? prices.Min() : roomType.BasePrice;
        var maxPrice = prices.Count > 0 ? prices.Max() : roomType.BasePrice;
        var avgPrice = prices.Count > 0 ? (int)Math.Round(prices.Average()) : roomType.BasePrice;

        return Ok(new RoomTypeDto(
            roomType.Id,
            roomType.Name,
            roomType.Description,
            roomType.BasePrice,
            roomType.DefaultCapacity,
            roomType.ImageUrl,
            roomType.CreatedAt,
            matching.Count,
            matching.Count(m => m.Status == "Available"),
            minPrice,
            maxPrice,
            avgPrice
        ));
    }

    [HttpDelete("{id:int}")]
    [Authorize(Policy = "StaffAccess")]
    public async Task<IActionResult> DeleteRoomType(int id, CancellationToken cancellationToken)
    {
        var roomType = await _context.RoomTypes
            .FirstOrDefaultAsync(rt => rt.Id == id, cancellationToken);

        if (roomType is null)
        {
            return NotFound(new { message = "Room type not found." });
        }

        var assignedRoomsCount = await _context.Rooms
            .CountAsync(r => r.Category.ToLower() == roomType.Name.ToLower(), cancellationToken);

        if (assignedRoomsCount > 0)
        {
            return Conflict(new
            {
                message = $"Cannot delete room type '{roomType.Name}' because {assignedRoomsCount} room(s) currently belong to it. Please reassign those rooms before deleting this category."
            });
        }

        _context.RoomTypes.Remove(roomType);
        await _context.SaveChangesAsync(cancellationToken);

        await _auditService.LogAsync(
            action: "DeleteRoomType",
            category: "Rooms",
            entityName: "RoomType",
            entityId: id.ToString(),
            details: $"Deleted room type '{roomType.Name}'",
            oldValues: new { roomType.Name, roomType.BasePrice }
        );

        return NoContent();
    }
}
