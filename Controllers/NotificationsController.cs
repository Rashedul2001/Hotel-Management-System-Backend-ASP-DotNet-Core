using System.Security.Claims;
using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Controllers;

[Route("api/[controller]")]
[ApiController]
public class NotificationsController(
    ApplicationDbContext context,
    UserManager<ApplicationUser> userManager) : ControllerBase
{
    private readonly ApplicationDbContext _context = context;
    private readonly UserManager<ApplicationUser> _userManager = userManager;

    private async Task<(string? userId, bool isStaff)> GetCurrentUserInfoAsync()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId))
        {
            return (null, false);
        }

        var user = await _userManager.FindByIdAsync(userId);
        if (user is null)
        {
            return (userId, false);
        }

        var roles = await _userManager.GetRolesAsync(user);
        bool isStaff = roles.Any(r =>
            string.Equals(r, "SuperAdmin", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(r, "Admin", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(r, "Manager", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(r, "Receptionist", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(r, "Staff", StringComparison.OrdinalIgnoreCase));

        return (userId, isStaff);
    }

    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> GetNotifications(
        [FromQuery] string? role,
        [FromQuery] string? filter,
        [FromQuery] string? type,
        [FromQuery] int limit = 50,
        CancellationToken cancellationToken = default)
    {
        var (userId, isStaffUser) = await GetCurrentUserInfoAsync();
        bool isStaff = isStaffUser || string.Equals(role, "staff", StringComparison.OrdinalIgnoreCase);

        var query = _context.Notifications.AsNoTracking();

        if (isStaff)
        {
            // Staff sees all staff-targeted notifications, general announcements, and direct messages
            query = query.Where(n =>
                n.TargetRole == "Staff" ||
                n.TargetRole == "All" ||
                (userId != null && n.UserId == userId));
        }
        else if (!string.IsNullOrEmpty(userId))
        {
            // Logged in guest sees their direct notifications and guest broadcasts
            query = query.Where(n =>
                n.UserId == userId ||
                (n.UserId == null && (n.TargetRole == "Guest" || n.TargetRole == "All")));
        }
        else
        {
            // Guest sees general and guest notifications
            query = query.Where(n => n.TargetRole == "All" || n.TargetRole == "Guest");
        }

        if (string.Equals(filter, "unread", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(n => !n.IsRead);
        }

        if (!string.IsNullOrWhiteSpace(type) && !string.Equals(type, "all", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(n => n.Type.ToLower() == type.Trim().ToLower());
        }

        var list = await query
            .OrderByDescending(n => n.CreatedAt)
            .Take(limit)
            .Select(n => new
            {
                id = n.Id.ToString(),
                intId = n.Id,
                title = n.Title,
                message = n.Message,
                type = n.Type,
                link = n.Link,
                read = n.IsRead,
                isRead = n.IsRead,
                timestamp = GetRelativeTime(n.CreatedAt),
                createdAt = n.CreatedAt
            })
            .ToListAsync(cancellationToken);

        return Ok(list);
    }

    [HttpGet("unread-count")]
    [AllowAnonymous]
    public async Task<IActionResult> GetUnreadCount(
        [FromQuery] string? role,
        CancellationToken cancellationToken)
    {
        var (userId, isStaffUser) = await GetCurrentUserInfoAsync();
        bool isStaff = isStaffUser || string.Equals(role, "staff", StringComparison.OrdinalIgnoreCase);

        var query = _context.Notifications.AsNoTracking().Where(n => !n.IsRead);

        if (isStaff)
        {
            query = query.Where(n =>
                n.TargetRole == "Staff" ||
                n.TargetRole == "All" ||
                (userId != null && n.UserId == userId));
        }
        else if (!string.IsNullOrEmpty(userId))
        {
            query = query.Where(n =>
                n.UserId == userId ||
                (n.UserId == null && (n.TargetRole == "Guest" || n.TargetRole == "All")));
        }
        else
        {
            query = query.Where(n => n.TargetRole == "All" || n.TargetRole == "Guest");
        }

        var count = await query.CountAsync(cancellationToken);
        return Ok(new { count });
    }

    [HttpPatch("{id:int}/read")]
    [AllowAnonymous]
    public async Task<IActionResult> MarkAsRead(int id, CancellationToken cancellationToken)
    {
        var notif = await _context.Notifications.FirstOrDefaultAsync(n => n.Id == id, cancellationToken);
        if (notif is null)
        {
            return NotFound(new { message = $"Notification #{id} not found." });
        }

        notif.IsRead = true;
        await _context.SaveChangesAsync(cancellationToken);

        return Ok(new { id, isRead = true, message = "Notification marked as read." });
    }

    [HttpPatch("read-all")]
    [AllowAnonymous]
    public async Task<IActionResult> MarkAllAsRead(CancellationToken cancellationToken)
    {
        var (userId, isStaff) = await GetCurrentUserInfoAsync();

        var query = _context.Notifications.Where(n => !n.IsRead);

        if (isStaff)
        {
            query = query.Where(n =>
                n.TargetRole == "Staff" ||
                n.TargetRole == "All" ||
                (userId != null && n.UserId == userId));
        }
        else if (!string.IsNullOrEmpty(userId))
        {
            query = query.Where(n =>
                n.UserId == userId ||
                (n.UserId == null && (n.TargetRole == "Guest" || n.TargetRole == "All")));
        }
        else
        {
            return Ok(new { count = 0, message = "No active notifications." });
        }

        var unreadList = await query.ToListAsync(cancellationToken);
        foreach (var item in unreadList)
        {
            item.IsRead = true;
        }

        await _context.SaveChangesAsync(cancellationToken);

        return Ok(new { count = unreadList.Count, message = "All notifications marked as read." });
    }

    [HttpDelete("{id:int}")]
    [AllowAnonymous]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var notif = await _context.Notifications.FirstOrDefaultAsync(n => n.Id == id, cancellationToken);
        if (notif is null)
        {
            return NotFound(new { message = $"Notification #{id} not found." });
        }

        _context.Notifications.Remove(notif);
        await _context.SaveChangesAsync(cancellationToken);

        return Ok(new { id, message = "Notification deleted." });
    }

    [HttpDelete("clear-all")]
    [AllowAnonymous]
    public async Task<IActionResult> ClearAll(CancellationToken cancellationToken)
    {
        var (userId, isStaff) = await GetCurrentUserInfoAsync();

        var query = _context.Notifications.AsQueryable();

        if (isStaff)
        {
            query = query.Where(n =>
                n.TargetRole == "Staff" ||
                (userId != null && n.UserId == userId));
        }
        else if (!string.IsNullOrEmpty(userId))
        {
            query = query.Where(n => n.UserId == userId);
        }

        var list = await query.ToListAsync(cancellationToken);
        _context.Notifications.RemoveRange(list);
        await _context.SaveChangesAsync(cancellationToken);

        return Ok(new { count = list.Count, message = "Notifications cleared." });
    }

    private static string GetRelativeTime(DateTime utcTime)
    {
        var span = DateTime.UtcNow - utcTime;
        if (span.TotalMinutes < 1) return "Just now";
        if (span.TotalMinutes < 60) return $"{(int)span.TotalMinutes}m ago";
        if (span.TotalHours < 24) return $"{(int)span.TotalHours}h ago";
        if (span.TotalDays < 7) return $"{(int)span.TotalDays}d ago";
        return utcTime.ToString("MMM d");
    }
}
