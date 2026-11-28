using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Entities.Authorization;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Controllers;

[Route("api/[controller]")]
[ApiController]
[Authorize]
public class NotificationsController(
    ApplicationDbContext context,
    IPmsAccessService pmsAccess) : ControllerBase
{
    private readonly ApplicationDbContext _context = context;
    private readonly IPmsAccessService _pmsAccess = pmsAccess;

    private static List<string> BuildAllowedTargets(PmsCallerContext caller)
    {
        var targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "All" };

        if (caller.IsSuperAdmin)
        {
            targets.Add("Staff");
            targets.Add(Roles.SuperAdmin);
            targets.Add(Roles.Admin);
            targets.Add($"{Roles.Admin},{Roles.FrontDeskManager}");
            targets.Add($"{Roles.FrontDeskManager},{Roles.Admin}");
            targets.Add(Roles.FrontDeskManager);
            targets.Add(Roles.HotelServiceManager);
            targets.Add(Roles.RestaurantManager);
            targets.Add(Roles.FinanceManager);
        }
        else if (caller.IsAdmin)
        {
            targets.Add("Staff");
            targets.Add(Roles.Admin);
            targets.Add($"{Roles.Admin},{Roles.FrontDeskManager}");
            targets.Add($"{Roles.FrontDeskManager},{Roles.Admin}");
            targets.Add(Roles.HotelServiceManager);
            targets.Add(Roles.RestaurantManager);
            targets.Add(Roles.FinanceManager);
        }
        else
        {
            if (caller.IsAnyManager || caller.IsStaff)
            {
                targets.Add("Staff");
            }
            if (caller.IsFrontDeskManager)
            {
                targets.Add(Roles.FrontDeskManager);
                targets.Add($"{Roles.Admin},{Roles.FrontDeskManager}");
                targets.Add($"{Roles.FrontDeskManager},{Roles.Admin}");
            }
            if (caller.IsHotelServiceManager)
            {
                targets.Add(Roles.HotelServiceManager);
                targets.Add("HotelService");
            }
            if (caller.IsRestaurantManager)
            {
                targets.Add(Roles.RestaurantManager);
                targets.Add("Restaurant");
            }
            if (caller.IsFinanceManager)
            {
                targets.Add(Roles.FinanceManager);
            }
        }

        return targets.ToList();
    }

    private IQueryable<Notification> FilterVisibleNotifications(
        IQueryable<Notification> baseQuery,
        PmsCallerContext? caller,
        bool asGuest)
    {
        if (caller is null)
        {
            return baseQuery.Where(n => n.UserId == null && (n.TargetRole == "All" || n.TargetRole == "Guest"));
        }

        var isPmsCaller = caller.Roles.Any(r => Roles.PmsRoles.Contains(r, StringComparer.OrdinalIgnoreCase));
        if (!isPmsCaller || asGuest)
        {
            return baseQuery.Where(n =>
                n.UserId == caller.UserId ||
                (n.UserId == null && (n.TargetRole == "Guest" || n.TargetRole == "All")));
        }

        var allowedTargets = BuildAllowedTargets(caller);
        return baseQuery.Where(n =>
            n.UserId == caller.UserId ||
            (n.UserId == null && allowedTargets.Contains(n.TargetRole)));
    }

    [HttpGet]
    public async Task<IActionResult> GetNotifications(
        [FromQuery] string? role,
        [FromQuery] string? filter,
        [FromQuery] string? type,
        [FromQuery] int limit = 50,
        CancellationToken cancellationToken = default)
    {
        var caller = await _pmsAccess.GetCallerContextAsync(User, cancellationToken);
        bool asGuest = string.Equals(role, "guest", StringComparison.OrdinalIgnoreCase);

        var query = FilterVisibleNotifications(_context.Notifications.AsNoTracking(), caller, asGuest);

        if (string.Equals(filter, "unread", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(n => !n.IsRead);
        }

        if (!string.IsNullOrWhiteSpace(type) && !string.Equals(type, "all", StringComparison.OrdinalIgnoreCase))
        {
            var t = type.Trim().ToLower();
            query = query.Where(n => n.Type.ToLower() == t);
        }

        var list = await query
            .OrderByDescending(n => n.CreatedAt)
            .Take(Math.Clamp(limit, 1, 200))
            .Select(n => new
            {
                id = n.Id.ToString(),
                intId = n.Id,
                title = n.Title,
                message = n.Message,
                type = n.Type,
                link = n.Link,
                targetRole = n.TargetRole,
                read = n.IsRead,
                isRead = n.IsRead,
                timestamp = GetRelativeTime(n.CreatedAt),
                createdAt = n.CreatedAt
            })
            .ToListAsync(cancellationToken);

        return Ok(list);
    }

    [HttpGet("unread-count")]
    public async Task<IActionResult> GetUnreadCount(
        [FromQuery] string? role,
        CancellationToken cancellationToken)
    {
        var caller = await _pmsAccess.GetCallerContextAsync(User, cancellationToken);
        bool asGuest = string.Equals(role, "guest", StringComparison.OrdinalIgnoreCase);

        var query = FilterVisibleNotifications(_context.Notifications.AsNoTracking().Where(n => !n.IsRead), caller, asGuest);
        var count = await query.CountAsync(cancellationToken);
        return Ok(new { count });
    }

    [HttpGet("pms-badges")]
    [Authorize(Policy = "StaffAccess")]
    public async Task<IActionResult> GetPmsSidebarBadges(CancellationToken cancellationToken)
    {
        var caller = await _pmsAccess.GetCallerContextAsync(User, cancellationToken);
        if (caller is null) return Unauthorized();

        // 1. User's My Notifications (unread personal + role notifications)
        var myNotifications = await FilterVisibleNotifications(
            _context.Notifications.AsNoTracking().Where(n => !n.IsRead),
            caller,
            asGuest: false
        ).CountAsync(cancellationToken);

        // 2. Guest Inquiries (Pending messages visible to caller's role)
        int guestInquiries = 0;
        if (caller.IsSuperAdmin)
        {
            guestInquiries = await _context.ContactMessages
                .AsNoTracking()
                .CountAsync(c => c.Status == ContactStatus.Pending, cancellationToken);
        }
        else if (caller.IsAdmin && !caller.IsFrontDeskManager)
        {
            guestInquiries = await _context.ContactMessages
                .AsNoTracking()
                .CountAsync(c => c.Status == ContactStatus.Pending && (c.InquiryType == "general" || c.InquiryType == "events"), cancellationToken);
        }
        else if (caller.IsFrontDeskManager)
        {
            guestInquiries = await _context.ContactMessages
                .AsNoTracking()
                .CountAsync(c => c.Status == ContactStatus.Pending && (c.InquiryType == "general" || c.InquiryType == "reservation"), cancellationToken);
        }

        // 3. Assigned Tasks strictly assigned to this user (Pending or InProgress)
        var assignedTasks = await _context.StaffTasks
            .AsNoTracking()
            .CountAsync(t =>
                t.AssignedToUserId == caller.UserId &&
                (t.Status == "Pending" || t.Status == "InProgress"),
                cancellationToken);

        // 4. Department-scoped operational badges
        int pendingReservations = 0;
        if (caller.IsAdmin || caller.IsFrontDeskManager)
        {
            pendingReservations = await _context.Bookings
                .AsNoTracking()
                .CountAsync(b => b.Status == BookingStatus.PendingPayment, cancellationToken);
        }

        int openMaintenance = 0;
        if (caller.IsAdmin || caller.IsHotelServiceManager)
        {
            openMaintenance = await _context.MaintenanceWorkOrders
                .AsNoTracking()
                .CountAsync(w => w.Status != "Resolved", cancellationToken);
        }

        int lowStockInventory = 0;
        if (caller.IsAdmin)
        {
            lowStockInventory = await _context.InventoryItems
                .AsNoTracking()
                .CountAsync(i => i.CurrentStock <= i.ReorderThreshold, cancellationToken);
        }
        else if (caller.IsHotelServiceManager)
        {
            lowStockInventory = await _context.InventoryItems
                .AsNoTracking()
                .CountAsync(i => i.DepartmentScope == "HotelService" && i.CurrentStock <= i.ReorderThreshold, cancellationToken);
        }
        else if (caller.IsRestaurantManager)
        {
            lowStockInventory = await _context.InventoryItems
                .AsNoTracking()
                .CountAsync(i => i.DepartmentScope == "Restaurant" && i.CurrentStock <= i.ReorderThreshold, cancellationToken);
        }
        else if (caller.IsFrontDeskManager)
        {
            lowStockInventory = await _context.InventoryItems
                .AsNoTracking()
                .CountAsync(i => i.DepartmentScope == "FrontDesk" && i.CurrentStock <= i.ReorderThreshold, cancellationToken);
        }

        int pendingFundRequests = 0;
        if (caller.IsAdmin || caller.IsFinanceManager)
        {
            pendingFundRequests = await _context.FundRequests
                .AsNoTracking()
                .CountAsync(f => f.Status == "Pending", cancellationToken);
        }

        return Ok(new
        {
            myNotifications,
            guestInquiries,
            assignedTasks,
            notificationsTotal = myNotifications + guestInquiries + assignedTasks,
            pendingReservations,
            openMaintenance,
            lowStockInventory,
            pendingFundRequests
        });
    }

    [HttpPatch("{id:int}/read")]
    public async Task<IActionResult> MarkAsRead(int id, CancellationToken cancellationToken)
    {
        var caller = await _pmsAccess.GetCallerContextAsync(User, cancellationToken);
        if (caller is null) return Unauthorized();

        var notif = await FilterVisibleNotifications(
            _context.Notifications.Where(n => n.Id == id),
            caller,
            asGuest: false
        ).FirstOrDefaultAsync(cancellationToken);

        if (notif is null)
        {
            var exists = await _context.Notifications.AnyAsync(n => n.Id == id, cancellationToken);
            return exists ? Forbid() : NotFound(new { message = $"Notification #{id} not found." });
        }

        notif.IsRead = true;
        await _context.SaveChangesAsync(cancellationToken);

        return Ok(new { id, isRead = true, message = "Notification marked as read." });
    }

    [HttpPatch("read-all")]
    public async Task<IActionResult> MarkAllAsRead([FromQuery] string? role, CancellationToken cancellationToken)
    {
        var caller = await _pmsAccess.GetCallerContextAsync(User, cancellationToken);
        if (caller is null) return Ok(new { count = 0, message = "No active notifications." });

        bool asGuest = string.Equals(role, "guest", StringComparison.OrdinalIgnoreCase);
        var unreadList = await FilterVisibleNotifications(
            _context.Notifications.Where(n => !n.IsRead),
            caller,
            asGuest
        ).ToListAsync(cancellationToken);

        foreach (var item in unreadList)
        {
            item.IsRead = true;
        }

        await _context.SaveChangesAsync(cancellationToken);

        return Ok(new { count = unreadList.Count, message = "All notifications marked as read." });
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var caller = await _pmsAccess.GetCallerContextAsync(User, cancellationToken);
        if (caller is null) return Unauthorized();

        var notif = await FilterVisibleNotifications(
            _context.Notifications.Where(n => n.Id == id),
            caller,
            asGuest: false
        ).FirstOrDefaultAsync(cancellationToken);

        if (notif is null)
        {
            var exists = await _context.Notifications.AnyAsync(n => n.Id == id, cancellationToken);
            return exists ? Forbid() : NotFound(new { message = $"Notification #{id} not found." });
        }

        _context.Notifications.Remove(notif);
        await _context.SaveChangesAsync(cancellationToken);

        return Ok(new { id, message = "Notification deleted." });
    }

    [HttpDelete("clear-all")]
    public async Task<IActionResult> ClearAll([FromQuery] string? role, CancellationToken cancellationToken)
    {
        var caller = await _pmsAccess.GetCallerContextAsync(User, cancellationToken);
        if (caller is null) return Unauthorized();

        bool asGuest = string.Equals(role, "guest", StringComparison.OrdinalIgnoreCase);
        var list = await FilterVisibleNotifications(
            _context.Notifications.AsQueryable(),
            caller,
            asGuest
        ).ToListAsync(cancellationToken);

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
