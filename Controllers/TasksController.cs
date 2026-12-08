using System.ComponentModel.DataAnnotations;
using Hotel_Management_System_Backend_dotNet.Common.Constants;
using Hotel_Management_System_Backend_dotNet.Common.Time;
using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Entities.Authorization;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Controllers;

[Route("api/tasks")]
[ApiController]
[Authorize(Policy = "StaffAccess")]
public class TasksController(
    ApplicationDbContext dbContext,
    UserManager<ApplicationUser> userManager,
    IPmsAccessService pmsAccess,
    INotificationDispatcher notificationDispatcher,
    IAuditService auditService) : ControllerBase
{
    private readonly ApplicationDbContext _dbContext = dbContext;
    private readonly UserManager<ApplicationUser> _userManager = userManager;
    private readonly IPmsAccessService _pmsAccess = pmsAccess;
    private readonly INotificationDispatcher _notificationDispatcher = notificationDispatcher;
    private readonly IAuditService _auditService = auditService;

    private string InferCategoryFromCaller(PmsCallerContext caller, string? requestedCategory)
    {
        if (caller.IsAdmin && !string.IsNullOrWhiteSpace(requestedCategory))
            return requestedCategory.Trim();

        if (caller.IsFrontDeskManager) return "FrontDesk";
        if (caller.IsRestaurantManager) return "Restaurant";
        if (caller.IsFinanceManager) return "Finance";
        if (caller.IsHotelServiceManager)
        {
            if (string.Equals(requestedCategory, "Maintenance", StringComparison.OrdinalIgnoreCase))
                return "Maintenance";
            return "Housekeeping";
        }
        return string.IsNullOrWhiteSpace(requestedCategory) ? "General" : requestedCategory.Trim();
    }

    private static bool IsUserInManagerScope(PmsCallerContext caller, string? targetDeptName, IReadOnlyList<string> targetRoles)
    {
        if (caller.IsAdmin) return true;
        if (targetRoles.Contains(Roles.SuperAdmin, StringComparer.OrdinalIgnoreCase) ||
            targetRoles.Contains(Roles.Admin, StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }

        if (caller.CanAccessDepartmentScope(targetDeptName)) return true;

        // Also match if target has the same departmentId as caller
        return false;
    }

    // GET: api/tasks/assigned
    [HttpGet("assigned")]
    [HttpGet("my")]
    public async Task<IActionResult> GetMyAssignedTasks(
        [FromQuery] string? status,
        CancellationToken cancellationToken)
    {
        var caller = await _pmsAccess.GetCallerContextAsync(User, cancellationToken);
        if (caller is null) return Unauthorized();

        var query = _dbContext.StaffTasks
            .AsNoTracking()
            .Include(t => t.Department)
            .Include(t => t.AssignedByUser)
            .Include(t => t.AssignedToUser)
            .Where(t => t.AssignedToUserId == caller.UserId);

        if (!string.IsNullOrWhiteSpace(status) && !status.Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            var s = status.Trim().ToLower();
            query = query.Where(t => t.Status.ToLower() == s);
        }

        var items = await query
            .OrderBy(t => t.Status == "Done" || t.Status == "Cancelled" ? 1 : 0)
            .ThenByDescending(t => t.CreatedAt)
            .Select(t => new
            {
                t.Id,
                t.Title,
                t.Description,
                t.Category,
                t.Priority,
                t.Status,
                t.DepartmentId,
                DepartmentName = t.Department != null ? t.Department.Name : null,
                t.AssignedToUserId,
                AssignedToName = t.AssignedToUser != null ? t.AssignedToUser.FullName : caller.FullName,
                t.AssignedByUserId,
                AssignedByName = t.AssignedByUser != null ? t.AssignedByUser.FullName : "Manager",
                t.LinkedEntityType,
                t.LinkedEntityId,
                t.DueAt,
                t.CompletedAt,
                t.CompletionNotes,
                t.CreatedAt
            })
            .ToListAsync(cancellationToken);

        return Ok(new
        {
            pending = items.Count(t => t.Status == "Pending"),
            inProgress = items.Count(t => t.Status == "InProgress"),
            done = items.Count(t => t.Status == "Done"),
            items
        });
    }

    // GET: api/tasks/manage
    [HttpGet("manage")]
    [Authorize(Policy = "ManagerAccess")]
    public async Task<IActionResult> GetManagedTasks(
        [FromQuery] string? status,
        [FromQuery] string? category,
        CancellationToken cancellationToken)
    {
        var caller = await _pmsAccess.GetCallerContextAsync(User, cancellationToken);
        if (caller is null) return Unauthorized();

        var query = _dbContext.StaffTasks
            .AsNoTracking()
            .Include(t => t.Department)
            .Include(t => t.AssignedToUser)
            .Include(t => t.AssignedByUser)
            .AsQueryable();

        if (!caller.IsAdmin)
        {
            var allowedCategories = new List<string>();
            if (caller.IsFrontDeskManager) allowedCategories.Add("FrontDesk");
            if (caller.IsHotelServiceManager) { allowedCategories.Add("Housekeeping"); allowedCategories.Add("Maintenance"); }
            if (caller.IsRestaurantManager) allowedCategories.Add("Restaurant");
            if (caller.IsFinanceManager) allowedCategories.Add("Finance");

            query = query.Where(t =>
                t.AssignedByUserId == caller.UserId ||
                (caller.DepartmentId != null && t.DepartmentId == caller.DepartmentId) ||
                allowedCategories.Contains(t.Category));
        }

        if (!string.IsNullOrWhiteSpace(status) && !status.Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            var s = status.Trim().ToLower();
            query = query.Where(t => t.Status.ToLower() == s);
        }

        if (!string.IsNullOrWhiteSpace(category) && !category.Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            var c = category.Trim().ToLower();
            query = query.Where(t => t.Category.ToLower() == c);
        }

        var items = await query
            .OrderByDescending(t => t.CreatedAt)
            .Take(200)
            .Select(t => new
            {
                t.Id,
                t.Title,
                t.Description,
                t.Category,
                t.Priority,
                t.Status,
                t.DepartmentId,
                DepartmentName = t.Department != null ? t.Department.Name : null,
                t.AssignedToUserId,
                AssignedToName = t.AssignedToUser != null ? t.AssignedToUser.FullName : "Staff",
                AssignedToEmail = t.AssignedToUser != null ? t.AssignedToUser.Email : null,
                t.AssignedByUserId,
                AssignedByName = t.AssignedByUser != null ? t.AssignedByUser.FullName : "Manager",
                t.DueAt,
                t.CompletedAt,
                t.CompletionNotes,
                t.CreatedAt
            })
            .ToListAsync(cancellationToken);

        return Ok(items);
    }

    // GET: api/tasks/assignable-staff
    [HttpGet("assignable-staff")]
    [Authorize(Policy = "ManagerAccess")]
    public async Task<IActionResult> GetAssignableStaff(
        [FromQuery] string? departmentKeyword,
        CancellationToken cancellationToken)
    {
        var caller = await _pmsAccess.GetCallerContextAsync(User, cancellationToken);
        if (caller is null) return Unauthorized();

        var staffMembers = await _dbContext.StaffMembers
            .AsNoTracking()
            .Include(s => s.Department)
            .Include(s => s.Designation)
            .Include(s => s.User)
            .Where(s => s.UserId != null && s.Status != "Terminated" && s.Status != "Suspended")
            .OrderBy(s => s.FirstName)
            .ToListAsync(cancellationToken);

        var results = new List<object>();

        foreach (var s in staffMembers)
        {
            if (s.User is null || string.IsNullOrWhiteSpace(s.UserId)) continue;
            var deptName = s.Department?.Name ?? s.User.Department?.Name;

            if (!caller.IsAdmin)
            {
                bool allowed = caller.DepartmentId != null && s.DepartmentId == caller.DepartmentId;
                if (!allowed && !string.IsNullOrWhiteSpace(deptName))
                {
                    allowed = caller.CanAccessDepartmentScope(deptName);
                }
                if (!allowed) continue;
            }
            else if (!string.IsNullOrWhiteSpace(departmentKeyword))
            {
                if (string.IsNullOrWhiteSpace(deptName) ||
                    !deptName.Contains(departmentKeyword, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
            }

            var roles = await _userManager.GetRolesAsync(s.User);
            if (!caller.IsSuperAdmin && roles.Contains(Roles.SuperAdmin)) continue;

            results.Add(new
            {
                userId = s.UserId,
                staffId = s.Id,
                staffCode = s.StaffCode,
                fullName = s.FullName,
                email = s.Email,
                departmentId = s.DepartmentId,
                departmentName = deptName ?? "General",
                designation = s.Designation?.Title,
                shift = s.Shift,
                roles
            });
        }

        // Fallback: include direct PMS users with Staff role and DepartmentId even if no StaffMember record exists yet
        var seenUserIds = results.Select(r => (string)((dynamic)r).userId).ToHashSet();
        var usersWithDept = await _dbContext.Users
            .AsNoTracking()
            .Include(u => u.Department)
            .Where(u => !seenUserIds.Contains(u.Id) && (u.LockoutEnd == null || u.LockoutEnd <= DateTimeOffset.UtcNow))
            .ToListAsync(cancellationToken);

        foreach (var u in usersWithDept)
        {
            var roles = await _userManager.GetRolesAsync(u);
            if (!roles.Any(r => Roles.PmsRoles.Contains(r))) continue;
            if (!caller.IsSuperAdmin && roles.Contains(Roles.SuperAdmin)) continue;

            var deptName = u.Department?.Name;
            if (!caller.IsAdmin)
            {
                bool allowed = (caller.DepartmentId != null && u.DepartmentId == caller.DepartmentId) ||
                               (!string.IsNullOrWhiteSpace(deptName) && caller.CanAccessDepartmentScope(deptName));
                if (!allowed) continue;
            }
            else if (!string.IsNullOrWhiteSpace(departmentKeyword))
            {
                if (string.IsNullOrWhiteSpace(deptName) ||
                    !deptName.Contains(departmentKeyword, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
            }

            results.Add(new
            {
                userId = u.Id,
                staffId = (string?)null,
                staffCode = "USER",
                fullName = u.FullName,
                email = u.Email,
                departmentId = u.DepartmentId,
                departmentName = deptName ?? "General",
                designation = roles.FirstOrDefault(),
                shift = (string?)null,
                roles
            });
        }

        return Ok(results);
    }

    public sealed class CreateStaffTaskDto
    {
        [Required, MaxLength(200)]
        public string Title { get; set; } = string.Empty;

        [MaxLength(1000)]
        public string? Description { get; set; }

        [MaxLength(60)]
        public string? Category { get; set; }

        [MaxLength(30)]
        public string Priority { get; set; } = "Normal";

        [Required]
        public string AssignedToUserId { get; set; } = string.Empty;

        public DateTime? DueAt { get; set; }
    }

    // POST: api/tasks
    [HttpPost]
    [Authorize(Policy = "ManagerAccess")]
    public async Task<IActionResult> CreateTask(
        [FromBody] CreateStaffTaskDto dto,
        CancellationToken cancellationToken)
    {
        var caller = await _pmsAccess.GetCallerContextAsync(User, cancellationToken);
        if (caller is null) return Unauthorized();

        var assignee = await _dbContext.Users
            .Include(u => u.Department)
            .FirstOrDefaultAsync(u => u.Id == dto.AssignedToUserId, cancellationToken);

        if (assignee is null)
        {
            return NotFound(new { message = "Target staff user not found." });
        }

        var assigneeStaff = await _dbContext.StaffMembers
            .Include(s => s.Department)
            .FirstOrDefaultAsync(s => s.UserId == assignee.Id, cancellationToken);

        var targetDeptId = assignee.DepartmentId ?? assigneeStaff?.DepartmentId ?? caller.DepartmentId;
        var targetDeptName = assignee.Department?.Name ?? assigneeStaff?.Department?.Name ?? caller.DepartmentName;
        var targetRoles = (await _userManager.GetRolesAsync(assignee)).ToList();

        if (!caller.IsAdmin)
        {
            var sameDept = caller.DepartmentId != null && targetDeptId == caller.DepartmentId;
            if (!sameDept && !IsUserInManagerScope(caller, targetDeptName, targetRoles))
            {
                return StatusCode(StatusCodes.Status403Forbidden, new
                {
                    message = "Department managers can only assign tasks to members of their own department."
                });
            }
        }

        var category = InferCategoryFromCaller(caller, dto.Category);

        var task = new StaffTask
        {
            Title = dto.Title.Trim(),
            Description = dto.Description?.Trim(),
            Category = category,
            Priority = string.IsNullOrWhiteSpace(dto.Priority) ? "Normal" : dto.Priority.Trim(),
            Status = "Pending",
            DepartmentId = targetDeptId,
            AssignedToUserId = assignee.Id,
            AssignedByUserId = caller.UserId,
            DueAt = dto.DueAt?.ToUniversalTime(),
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

        _dbContext.StaffTasks.Add(task);
        await _dbContext.SaveChangesAsync(cancellationToken);

        await _notificationDispatcher.DispatchToUserAsync(
            assignee.Id,
            new NotificationDispatchRequest(
                Title: $"New Task Assigned ({category}): {task.Title}",
                Message: $"{caller.FullName} assigned you a {task.Priority} task{(task.DueAt.HasValue ? $" due {BdTimeHelper.FormatBdDateTime(task.DueAt.Value)}" : "")}.",
                Type: "task",
                Link: "/pms/tasks/assigned"
            ),
            NotificationCategory.General,
            saveToDatabase: true,
            cancellationToken: cancellationToken);

        await _auditService.LogAsync(
            action: "AssignStaffTask",
            category: category,
            entityName: "StaffTask",
            entityId: task.Id.ToString(),
            details: $"Assigned task '{task.Title}' to {assignee.FullName} ({category}, Priority: {task.Priority})"
        );

        return CreatedAtAction(nameof(GetMyAssignedTasks), new { id = task.Id }, new
        {
            task.Id,
            task.Title,
            task.Status,
            task.Category,
            task.Priority,
            task.AssignedToUserId,
            AssignedToName = assignee.FullName
        });
    }

    public sealed class UpdateTaskStatusDto
    {
        [Required]
        public string Status { get; set; } = string.Empty; // Pending | InProgress | Done | Cancelled

        [MaxLength(500)]
        public string? CompletionNotes { get; set; }
    }

    // PATCH: api/tasks/{id}/status
    [HttpPatch("{id:guid}/status")]
    public async Task<IActionResult> UpdateTaskStatus(
        Guid id,
        [FromBody] UpdateTaskStatusDto dto,
        CancellationToken cancellationToken)
    {
        var caller = await _pmsAccess.GetCallerContextAsync(User, cancellationToken);
        if (caller is null) return Unauthorized();

        var task = await _dbContext.StaffTasks
            .Include(t => t.Department)
            .Include(t => t.AssignedToUser)
            .FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

        if (task is null)
        {
            return NotFound(new { message = "Task not found." });
        }

        var isAssignee = task.AssignedToUserId == caller.UserId;
        var isManagerInDept = caller.IsAdmin ||
                              task.AssignedByUserId == caller.UserId ||
                              (caller.IsAnyManager && (
                                  caller.CanAccessDepartmentScope(task.Category) ||
                                  caller.CanAccessDepartmentScope(task.Department?.Name) ||
                                  (caller.DepartmentId != null && task.DepartmentId == caller.DepartmentId)));

        if (!isAssignee && !isManagerInDept)
        {
            return Forbid();
        }

        var normalizedStatus = dto.Status.Trim();
        var allowedStatuses = new[] { "Pending", "InProgress", "Done", "Cancelled" };
        if (!allowedStatuses.Contains(normalizedStatus, StringComparer.OrdinalIgnoreCase))
        {
            return BadRequest(new { message = "Invalid status. Allowed values: Pending, InProgress, Done, Cancelled." });
        }

        var canonicalStatus = allowedStatuses.First(s => s.Equals(normalizedStatus, StringComparison.OrdinalIgnoreCase));
        var oldStatus = task.Status;
        task.Status = canonicalStatus;
        task.UpdatedAt = DateTime.UtcNow;

        if (!string.IsNullOrWhiteSpace(dto.CompletionNotes))
        {
            task.CompletionNotes = dto.CompletionNotes.Trim();
        }

        if (canonicalStatus == "Done")
        {
            task.CompletedAt = DateTime.UtcNow;

            // Synchronize any linked HousekeepingTask or MaintenanceWorkOrder
            if (task.LinkedEntityType == "HousekeepingTask" && Guid.TryParse(task.LinkedEntityId, out var hkId))
            {
                var hkTask = await _dbContext.HousekeepingTasks.FirstOrDefaultAsync(h => h.Id == hkId, cancellationToken);
                if (hkTask != null && hkTask.Status != "Clean")
                {
                    hkTask.Status = "Inspection";
                }
            }
            else if (task.LinkedEntityType == "MaintenanceWorkOrder" && Guid.TryParse(task.LinkedEntityId, out var mntId))
            {
                var order = await _dbContext.MaintenanceWorkOrders
                    .Include(w => w.Room)
                    .FirstOrDefaultAsync(w => w.Id == mntId, cancellationToken);
                if (order != null && order.Status != "Resolved")
                {
                    order.Status = "Resolved";
                    order.ResolvedAt = DateTime.UtcNow;
                    if (order.Room != null && order.Room.Status == Common.Constants.Statuses.Maintenance)
                    {
                        var otherCritical = await _dbContext.MaintenanceWorkOrders
                            .AnyAsync(w => w.Id != order.Id && w.RoomId == order.Room.Id &&
                                           w.Status != "Resolved" && (w.Severity == "Critical" || w.Severity == "High"),
                                      cancellationToken);
                        if (!otherCritical)
                        {
                            order.Room.Status = Common.Constants.Statuses.Cleaning;
                            order.Room.UpdatedAt = DateTime.UtcNow;
                            if (!await _dbContext.HousekeepingTasks.AnyAsync(t => t.RoomId == order.Room.Id && t.Status != "Clean", cancellationToken))
                            {
                                _dbContext.HousekeepingTasks.Add(new HousekeepingTask
                                {
                                    RoomId = order.Room.Id,
                                    RoomNumber = order.Room.RoomNumber,
                                    RoomCategory = order.Room.Category,
                                    Priority = "Normal",
                                    Status = "Pending",
                                    AssignedAttendant = "Housekeeping Staff",
                                    DueTime = Common.Time.BdTimeHelper.FormatFutureBdTime(TimeSpan.FromHours(2)),
                                    CreatedAt = DateTime.UtcNow
                                });
                            }
                        }
                    }
                }
            }
        }
        else
        {
            task.CompletedAt = null;
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        // Notify assigning manager when staff marks task Done
        if (canonicalStatus == "Done" &&
            !string.IsNullOrWhiteSpace(task.AssignedByUserId) &&
            task.AssignedByUserId != caller.UserId)
        {
            await _notificationDispatcher.DispatchToUserAsync(
                task.AssignedByUserId,
                new NotificationDispatchRequest(
                    Title: $"Task Completed: {task.Title}",
                    Message: $"{caller.FullName} marked '{task.Title}' as Done.",
                    Type: "task",
                    Link: "/pms/tasks/assigned"
                ),
                NotificationCategory.General,
                saveToDatabase: true,
                cancellationToken: cancellationToken);
        }

        await _auditService.LogAsync(
            action: "UpdateTaskStatus",
            category: task.Category,
            entityName: "StaffTask",
            entityId: task.Id.ToString(),
            details: $"Updated task '{task.Title}' status from {oldStatus} to {canonicalStatus}",
            oldValues: new { Status = oldStatus },
            newValues: new { Status = canonicalStatus, task.CompletionNotes }
        );

        return Ok(new { task.Id, task.Status, task.CompletedAt, task.CompletionNotes });
    }

    // DELETE: api/tasks/{id}
    [HttpDelete("{id:guid}")]
    [Authorize(Policy = "ManagerAccess")]
    public async Task<IActionResult> DeleteTask(Guid id, CancellationToken cancellationToken)
    {
        var caller = await _pmsAccess.GetCallerContextAsync(User, cancellationToken);
        if (caller is null) return Unauthorized();

        var task = await _dbContext.StaffTasks.Include(t => t.Department).FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
        if (task is null) return NotFound(new { message = "Task not found." });

        if (!caller.IsAdmin &&
            task.AssignedByUserId != caller.UserId &&
            !caller.CanAccessDepartmentScope(task.Category) &&
            !caller.CanAccessDepartmentScope(task.Department?.Name))
        {
            return Forbid();
        }

        // Clear back-references on HousekeepingTasks / MaintenanceWorkOrders before removal
        await _dbContext.HousekeepingTasks
            .Where(h => h.StaffTaskId == id)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.StaffTaskId, (Guid?)null), cancellationToken);
        await _dbContext.MaintenanceWorkOrders
            .Where(w => w.StaffTaskId == id)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.StaffTaskId, (Guid?)null), cancellationToken);

        var title = task.Title;
        var cat = task.Category;
        _dbContext.StaffTasks.Remove(task);
        await _dbContext.SaveChangesAsync(cancellationToken);

        await _auditService.LogAsync(
            action: "DeleteTask",
            category: cat,
            entityName: "StaffTask",
            entityId: id.ToString(),
            details: $"Deleted staff task '{title}'"
        );

        return Ok(new { message = "Task deleted." });
    }
}
