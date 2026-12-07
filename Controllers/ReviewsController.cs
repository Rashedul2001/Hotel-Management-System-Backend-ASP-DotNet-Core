using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Hotel_Management_System_Backend_dotNet.Common.Constants;
using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Entities.Authorization;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Controllers;

[Route("api/[controller]")]
[ApiController]
[Authorize]
public class ReviewsController(
    ApplicationDbContext context,
    UserManager<ApplicationUser> userManager,
    IAuditService auditService) : ControllerBase
{
    private readonly ApplicationDbContext _context = context;
    private readonly UserManager<ApplicationUser> _userManager = userManager;
    private readonly IAuditService _auditService = auditService;

    [HttpGet("best")]
    [AllowAnonymous]
    public async Task<IActionResult> GetBestReviews([FromQuery] int limit = 12, CancellationToken cancellationToken = default)
    {
        var cappedLimit = Math.Clamp(limit, 3, 30);

        var reviews = await _context.Reviews
            .AsNoTracking()
            .Include(r => r.Room)
            .Where(r => !string.IsNullOrWhiteSpace(r.Comment) && r.Rating >= 4)
            .OrderByDescending(r => r.Rating)
            .ThenByDescending(r => r.CreatedAt)
            .Take(cappedLimit)
            .Select(r => new ReviewDto
            {
                Id = r.Id,
                RoomId = r.RoomId,
                RoomName = r.Room != null ? r.Room.Name : "Luxury Suite",
                UserId = r.UserId,
                UserName = !string.IsNullOrWhiteSpace(r.UserName) ? r.UserName : "Verified Guest",
                UserAvatar = r.UserAvatar,
                BookingId = r.BookingId,
                Rating = r.Rating,
                Comment = r.Comment,
                CreatedAt = r.CreatedAt
            })
            .ToListAsync(cancellationToken);

        return Ok(reviews);
    }

    [HttpGet("room/{roomId:guid}")]
    [AllowAnonymous]
    public async Task<IActionResult> GetRoomReviews(Guid roomId, CancellationToken cancellationToken)
    {
        var room = await _context.Rooms
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == roomId, cancellationToken);

        if (room is null)
        {
            return NotFound(new { message = "Room not found." });
        }

        var reviews = await _context.Reviews
            .AsNoTracking()
            .Where(r => r.RoomId == roomId)
            .OrderByDescending(r => r.CreatedAt)
            .ThenByDescending(r => r.Id)
            .Select(r => new ReviewDto
            {
                Id = r.Id,
                RoomId = r.RoomId,
                UserId = r.UserId,
                UserName = !string.IsNullOrWhiteSpace(r.UserName) ? r.UserName : "Verified Guest",
                UserAvatar = r.UserAvatar,
                BookingId = r.BookingId,
                Rating = r.Rating,
                Comment = r.Comment,
                CreatedAt = r.CreatedAt
            })
            .ToListAsync(cancellationToken);

        var totalReviews = reviews.Count;
        var averageRating = totalReviews > 0
            ? Math.Round(reviews.Average(r => r.Rating), 1)
            : (room.AverageRating > 0 ? room.AverageRating : 0.0);

        return Ok(new
        {
            roomId = room.Id,
            roomName = room.Name,
            averageRating,
            totalReviews,
            reviews
        });
    }

    [HttpGet("my-reviews")]
    [Authorize]
    public async Task<ActionResult<List<ReviewDto>>> GetMyReviews(CancellationToken cancellationToken)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        var userGuid = Guid.TryParse(user.Id, out var g) ? g : Guid.Empty;

        var reviews = await _context.Reviews
            .AsNoTracking()
            .Include(r => r.Room)
            .Where(r => r.UserId == userGuid)
            .OrderByDescending(r => r.CreatedAt)
            .Select(r => new ReviewDto
            {
                Id = r.Id,
                RoomId = r.RoomId,
                RoomName = r.Room != null ? r.Room.Name : "Room",
                UserId = r.UserId,
                UserName = !string.IsNullOrWhiteSpace(r.UserName) ? r.UserName : user.FullName,
                UserAvatar = r.UserAvatar ?? user.ProfilePictureUrl,
                BookingId = r.BookingId,
                Rating = r.Rating,
                Comment = r.Comment,
                CreatedAt = r.CreatedAt
            })
            .ToListAsync(cancellationToken);

        return Ok(reviews);
    }

    public class CreateReviewRequest
    {
        [Required]
        public Guid RoomId { get; set; }

        public Guid? BookingId { get; set; }

        [Range(1, 5, ErrorMessage = "Rating must be between 1 and 5 stars.")]
        public int Rating { get; set; }

        [Required]
        [StringLength(2000, MinimumLength = 5, ErrorMessage = "Review comment must be between 5 and 2000 characters.")]
        public string Comment { get; set; } = string.Empty;
    }

    [HttpPost]
    [Authorize]
    public async Task<IActionResult> CreateReview(
        [FromBody] CreateReviewRequest req,
        CancellationToken cancellationToken)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        var room = await _context.Rooms
            .FirstOrDefaultAsync(r => r.Id == req.RoomId, cancellationToken);

        if (room is null)
        {
            return NotFound(new { message = "Room not found." });
        }

        var userGuid = Guid.TryParse(user.Id, out var g) ? g : Guid.NewGuid();

        // Verify booking ownership, room match, and Completed status when bookingId is provided
        if (req.BookingId.HasValue)
        {
            var booking = await _context.Bookings
                .AsNoTracking()
                .FirstOrDefaultAsync(b => b.Id == req.BookingId.Value, cancellationToken);

            if (booking is null)
            {
                return NotFound(new { message = "Referenced booking was not found." });
            }

            if (booking.UserId != user.Id)
            {
                return Forbid();
            }

            if (booking.RoomId != req.RoomId)
            {
                return BadRequest(new { message = "The booking does not match the selected room." });
            }

            if (booking.Status != BookingStatus.Completed)
            {
                return BadRequest(new { message = "Reviews can only be submitted after your stay has been completed." });
            }

            var alreadyReviewed = await _context.Reviews
                .AnyAsync(r => r.BookingId == req.BookingId.Value && r.UserId == userGuid, cancellationToken);

            if (alreadyReviewed)
            {
                return Conflict(new { message = "You have already submitted a review for this stay." });
            }
        }

        var displayName = !string.IsNullOrWhiteSpace(user.FullName)
            ? user.FullName
            : (!string.IsNullOrWhiteSpace(user.UserName) ? user.UserName : "Verified Guest");

        var review = new Review
        {
            RoomId = req.RoomId,
            UserId = userGuid,
            BookingId = req.BookingId,
            Rating = Math.Clamp(req.Rating, 1, 5),
            Comment = req.Comment.Trim(),
            UserName = displayName,
            UserAvatar = user.ProfilePictureUrl,
            CreatedAt = DateTime.UtcNow
        };

        _context.Reviews.Add(review);
        await _context.SaveChangesAsync(cancellationToken);

        // Recalculate room's average rating and total reviews
        var roomReviews = await _context.Reviews
            .Where(r => r.RoomId == req.RoomId)
            .Select(r => r.Rating)
            .ToListAsync(cancellationToken);

        room.TotalReviews = roomReviews.Count;
        room.AverageRating = roomReviews.Count > 0
            ? Math.Round(roomReviews.Average(), 1)
            : 0;
        room.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync(cancellationToken);

        await _auditService.LogAsync(
            action: "CreateReview",
            category: "Reviews",
            entityName: "Review",
            entityId: review.Id.ToString(),
            details: $"Submitted {review.Rating}-star review for room '{room.Name}'",
            newValues: new { review.Rating, review.Comment, RoomId = room.Id, RoomName = room.Name }
        );

        return StatusCode(StatusCodes.Status201Created, new ReviewDto
        {
            Id = review.Id,
            RoomId = review.RoomId,
            RoomName = room.Name,
            UserId = review.UserId,
            UserName = review.UserName,
            UserAvatar = review.UserAvatar,
            BookingId = review.BookingId,
            Rating = review.Rating,
            Comment = review.Comment,
            CreatedAt = review.CreatedAt
        });
    }

    public class UpdateReviewRequest
    {
        [Range(1, 5, ErrorMessage = "Rating must be between 1 and 5 stars.")]
        public int Rating { get; set; }

        [Required]
        [StringLength(2000, MinimumLength = 5, ErrorMessage = "Review comment must be between 5 and 2000 characters.")]
        public string Comment { get; set; } = string.Empty;
    }

    [HttpPut("{id:int}")]
    [Authorize]
    public async Task<IActionResult> UpdateReview(int id, [FromBody] UpdateReviewRequest req, CancellationToken cancellationToken)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        var review = await _context.Reviews
            .Include(r => r.Room)
            .FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

        if (review is null)
        {
            return NotFound(new { message = "Review not found." });
        }

        var userGuid = Guid.TryParse(user.Id, out var g) ? g : Guid.Empty;
        var isAdmin = User.IsInRole(Roles.Admin) || User.IsInRole(Roles.SuperAdmin);

        if (!isAdmin && review.UserId != userGuid)
        {
            return Forbid();
        }

        var oldRating = review.Rating;
        var oldComment = review.Comment;

        review.Rating = Math.Clamp(req.Rating, 1, 5);
        review.Comment = req.Comment.Trim();

        await _context.SaveChangesAsync(cancellationToken);

        // Recalculate room ratings
        var roomReviews = await _context.Reviews
            .Where(r => r.RoomId == review.RoomId)
            .Select(r => r.Rating)
            .ToListAsync(cancellationToken);

        var room = await _context.Rooms.FirstOrDefaultAsync(r => r.Id == review.RoomId, cancellationToken);
        if (room is not null)
        {
            room.TotalReviews = roomReviews.Count;
            room.AverageRating = roomReviews.Count > 0
                ? Math.Round(roomReviews.Average(), 1)
                : 0;
            room.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync(cancellationToken);
        }

        await _auditService.LogAsync(
            action: "UpdateReview",
            category: "Reviews",
            entityName: "Review",
            entityId: id.ToString(),
            details: $"Updated review #{id} for room '{room?.Name}' to {review.Rating} stars",
            oldValues: new { Rating = oldRating, Comment = oldComment },
            newValues: new { review.Rating, review.Comment }
        );

        return Ok(new ReviewDto
        {
            Id = review.Id,
            RoomId = review.RoomId,
            RoomName = room != null ? room.Name : review.Room?.Name,
            UserId = review.UserId,
            UserName = review.UserName,
            UserAvatar = review.UserAvatar,
            BookingId = review.BookingId,
            Rating = review.Rating,
            Comment = review.Comment,
            CreatedAt = review.CreatedAt
        });
    }

    [HttpDelete("{id:int}")]
    [Authorize]
    public async Task<IActionResult> DeleteReview(int id, CancellationToken cancellationToken)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        var review = await _context.Reviews.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
        if (review is null)
        {
            return NotFound(new { message = "Review not found." });
        }

        var userGuid = Guid.TryParse(user.Id, out var g) ? g : Guid.Empty;
        var isAdmin = User.IsInRole(Roles.Admin) || User.IsInRole(Roles.SuperAdmin);

        if (!isAdmin && review.UserId != userGuid)
        {
            return Forbid();
        }

        var roomId = review.RoomId;
        _context.Reviews.Remove(review);
        await _context.SaveChangesAsync(cancellationToken);

        // Recalculate room ratings
        var remainingReviews = await _context.Reviews
            .Where(r => r.RoomId == roomId)
            .Select(r => r.Rating)
            .ToListAsync(cancellationToken);

        var room = await _context.Rooms.FirstOrDefaultAsync(r => r.Id == roomId, cancellationToken);
        if (room is not null)
        {
            room.TotalReviews = remainingReviews.Count;
            room.AverageRating = remainingReviews.Count > 0
                ? Math.Round(remainingReviews.Average(), 1)
                : 0;
            room.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync(cancellationToken);
        }

        await _auditService.LogAsync(
            action: "DeleteReview",
            category: "Reviews",
            entityName: "Review",
            entityId: id.ToString(),
            details: $"Deleted review #{id} for room {roomId}",
            oldValues: new { review.Rating, review.Comment, RoomId = roomId }
        );

        return NoContent();
    }
}

public sealed class ReviewDto
{
    public int Id { get; set; }
    public Guid RoomId { get; set; }
    public string? RoomName { get; set; }
    public Guid UserId { get; set; }
    public string UserName { get; set; } = string.Empty;
    public string? UserAvatar { get; set; }
    public Guid? BookingId { get; set; }
    public int Rating { get; set; }
    public string Comment { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}
