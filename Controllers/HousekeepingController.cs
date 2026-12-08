using System.ComponentModel.DataAnnotations;
using Hotel_Management_System_Backend_dotNet.Common.Constants;
using Hotel_Management_System_Backend_dotNet.Common.Time;
using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Entities.Authorization;
using Hotel_Management_System_Backend_dotNet.Hubs;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class HousekeepingController(
        ApplicationDbContext context,
        IAuditService auditService,
        IHubContext<DashboardHub> hubContext,
        UserManager<ApplicationUser> userManager,
        INotificationDispatcher notificationDispatcher,
        IPmsAccessService pmsAccessService) : ControllerBase
    {
        private readonly ApplicationDbContext _context = context;
        private readonly IAuditService _auditService = auditService;
        private readonly IHubContext<DashboardHub> _hubContext = hubContext;
        private readonly UserManager<ApplicationUser> _userManager = userManager;
        private readonly INotificationDispatcher _notificationDispatcher = notificationDispatcher;
        private readonly IPmsAccessService _pmsAccessService = pmsAccessService;

        private async Task<(bool Allowed, PmsCallerContext? Caller)> EnsureHousekeepingAccessAsync(CancellationToken ct)
        {
            var caller = await _pmsAccessService.GetCallerContextAsync(User, ct);
            if (caller is null) return (false, null);
            if (caller.IsAdmin || caller.IsHotelServiceManager) return (true, caller);
            if (caller.IsStaff && caller.CanAccessDepartmentScope("Housekeeping"))
            {
                return (true, caller);
            }
            return (false, caller);
        }

        // =========================================================================
        // 1. DASHBOARD & KPIS
        // =========================================================================
        [HttpGet("dashboard")]
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelServiceManager},{Roles.Staff}")]
        public async Task<IActionResult> GetDashboard(CancellationToken cancellationToken)
        {
            var (allowed, _) = await EnsureHousekeepingAccessAsync(cancellationToken);
            if (!allowed) return Forbid();
            var rooms = await _context.Rooms
                .AsNoTracking()
                .OrderBy(r => r.Floor)
                .ThenBy(r => r.RoomNumber)
                .ToListAsync(cancellationToken);

            var activeTasks = await _context.HousekeepingTasks
                .AsNoTracking()
                .OrderByDescending(t => t.CreatedAt)
                .ToListAsync(cancellationToken);

            var taskByRoomId = activeTasks
                .Where(t => t.Status != "Clean")
                .GroupBy(t => t.RoomId)
                .ToDictionary(g => g.Key, g => g.First());

            // Operational Room Counts
            var totalRooms = rooms.Count;
            var cleanRooms = rooms.Count(r => r.Status == Statuses.Available);
            var dirtyRooms = rooms.Count(r => r.Status == Statuses.Cleaning);
            var occupiedRooms = rooms.Count(r => r.Status == Statuses.Occupied);
            var maintenanceRooms = rooms.Count(r => r.Status == Statuses.Maintenance || r.Status == Statuses.Blocked);

            // Task Counts
            var pendingTasks = activeTasks.Count(t => t.Status == "Pending");
            var inProgressTasks = activeTasks.Count(t => t.Status == "InProgress");
            var inspectionTasks = activeTasks.Count(t => t.Status == "Inspection");
            var cleanTasksToday = activeTasks.Count(t => t.Status == "Clean" && t.CompletedAt.HasValue && t.CompletedAt.Value.Date == DateTime.UtcNow.Date);
            var urgentTasks = activeTasks.Count(t => (t.Priority == "Urgent" || t.Priority == "High") && t.Status != "Clean");

            // Floor Matrix
            var floorMatrix = rooms
                .GroupBy(r => r.Floor)
                .OrderBy(g => g.Key)
                .Select(g => new
                {
                    Floor = g.Key,
                    TotalRooms = g.Count(),
                    CleanCount = g.Count(r => r.Status == Statuses.Available),
                    DirtyCount = g.Count(r => r.Status == Statuses.Cleaning),
                    OccupiedCount = g.Count(r => r.Status == Statuses.Occupied),
                    MaintenanceCount = g.Count(r => r.Status == Statuses.Maintenance || r.Status == Statuses.Blocked),
                    Rooms = g.Select(r =>
                    {
                        taskByRoomId.TryGetValue(r.Id, out var task);
                        return new
                        {
                            r.Id,
                            r.RoomNumber,
                            r.Name,
                            r.Category,
                            r.Floor,
                            r.Status,
                            ActiveTask = task == null ? null : new
                            {
                                task.Id,
                                task.Priority,
                                task.Status,
                                task.AssignedAttendant,
                                task.DueTime,
                                task.IsOverdue
                            }
                        };
                    }).ToList()
                }).ToList();

            // Attendant Workload
            var attendants = await _context.StaffMembers
                .AsNoTracking()
                .Include(s => s.Department)
                .Where(s => s.Department != null &&
                            (s.Department.ScopeKey == DepartmentScopes.Housekeeping ||
                             s.Department.Name.Contains("Housekeeping")) &&
                            s.Status == "Active")
                .Select(s => new
                {
                    s.Id,
                    s.StaffCode,
                    FullName = s.FirstName + " " + s.LastName,
                    s.Phone,
                    s.Shift
                })
                .ToListAsync(cancellationToken);

            var attendantWorkload = attendants.Select(a =>
            {
                var assigned = activeTasks.Where(t => t.AssignedAttendant.Contains(a.FullName) || a.FullName.Contains(t.AssignedAttendant)).ToList();
                return new
                {
                    a.Id,
                    a.StaffCode,
                    a.FullName,
                    a.Phone,
                    a.Shift,
                    ActiveTasks = assigned.Count(t => t.Status != "Clean"),
                    CompletedToday = assigned.Count(t => t.Status == "Clean" && t.CompletedAt.HasValue && t.CompletedAt.Value.Date == DateTime.UtcNow.Date)
                };
            }).ToList();

            var recentTasks = activeTasks.Take(10).Select(t => new
            {
                t.Id,
                t.RoomId,
                t.RoomNumber,
                t.RoomCategory,
                t.Priority,
                t.Status,
                t.AssignedAttendant,
                t.DueTime,
                t.IsOverdue,
                t.CreatedAt,
                t.CompletedAt
            }).ToList();

            return Ok(new
            {
                summary = new
                {
                    totalRooms,
                    cleanRooms,
                    dirtyRooms,
                    occupiedRooms,
                    maintenanceRooms,
                    pendingTasks,
                    inProgressTasks,
                    inspectionTasks,
                    cleanTasksToday,
                    urgentTasks
                },
                floorMatrix,
                attendantWorkload,
                recentTasks
            });
        }

        // =========================================================================
        // 2. LIST CLEANING TASKS
        // =========================================================================
        [HttpGet("tasks")]
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelServiceManager},{Roles.Staff}")]
        public async Task<IActionResult> GetTasks(
            [FromQuery] string? status,
            [FromQuery] string? priority,
            [FromQuery] int? floor,
            [FromQuery] int? roomNumber,
            [FromQuery] string? attendant,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 50,
            CancellationToken cancellationToken = default)
        {
            var (allowed, _) = await EnsureHousekeepingAccessAsync(cancellationToken);
            if (!allowed) return Forbid();

            var query = _context.HousekeepingTasks
                .Include(t => t.Room)
                .AsNoTracking()
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(status) && !status.Equals("All", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(t => t.Status.ToLower() == status.ToLower());
            }

            if (!string.IsNullOrWhiteSpace(priority) && !priority.Equals("All", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(t => t.Priority.ToLower() == priority.ToLower());
            }

            if (roomNumber.HasValue)
            {
                query = query.Where(t => t.RoomNumber == roomNumber.Value);
            }

            if (floor.HasValue)
            {
                query = query.Where(t => t.Room != null && t.Room.Floor == floor.Value);
            }

            if (!string.IsNullOrWhiteSpace(attendant) && !attendant.Equals("All", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(t => t.AssignedAttendant.ToLower().Contains(attendant.ToLower()));
            }

            var totalCount = await query.CountAsync(cancellationToken);

            var tasks = await query
                .OrderByDescending(t => t.Priority == "Urgent")
                .ThenByDescending(t => t.Priority == "High")
                .ThenByDescending(t => t.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(t => new
                {
                    t.Id,
                    t.RoomId,
                    t.RoomNumber,
                    t.RoomCategory,
                    Floor = t.Room != null ? t.Room.Floor : 0,
                    CurrentRoomStatus = t.Room != null ? t.Room.Status : Statuses.Cleaning,
                    t.Priority,
                    t.Status,
                    t.AssignedAttendant,
                    t.AssignedUserId,
                    t.Notes,
                    t.StaffTaskId,
                    t.DueTime,
                    t.IsOverdue,
                    t.CreatedAt,
                    t.CompletedAt
                })
                .ToListAsync(cancellationToken);

            return Ok(new
            {
                totalCount,
                page,
                pageSize,
                tasks
            });
        }

        // =========================================================================
        // 3. CREATE MANUAL CLEANING TASK
        // =========================================================================
        public sealed class CreateHousekeepingTaskDto
        {
            [Required]
            public Guid RoomId { get; set; }

            public string? Priority { get; set; } // Urgent, High, Normal

            public string? AssignedAttendant { get; set; }

            public string? AssignedUserId { get; set; }

            public string? Notes { get; set; }

            public string? DueTime { get; set; }
        }

        [HttpPost("tasks")]
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelServiceManager},{Roles.Staff}")]
        public async Task<IActionResult> CreateTask(
            [FromBody] CreateHousekeepingTaskDto dto,
            CancellationToken cancellationToken)
        {
            var (allowed, caller) = await EnsureHousekeepingAccessAsync(cancellationToken);
            if (!allowed || caller is null) return Forbid();

            var room = await _context.Rooms.FirstOrDefaultAsync(r => r.Id == dto.RoomId, cancellationToken);
            if (room is null)
            {
                return NotFound(new { message = "Room not found." });
            }

            var priority = !string.IsNullOrWhiteSpace(dto.Priority) ? dto.Priority.Trim() : "Normal";
            var attendant = !string.IsNullOrWhiteSpace(dto.AssignedAttendant) ? dto.AssignedAttendant.Trim() : "Housekeeping Staff";
            var dueTime = !string.IsNullOrWhiteSpace(dto.DueTime)
                ? BdTimeHelper.NormalizeToBdAmPm(dto.DueTime)
                : BdTimeHelper.FormatFutureBdTime(TimeSpan.FromHours(2));

            ApplicationUser? assignee = null;
            if (!string.IsNullOrWhiteSpace(dto.AssignedUserId))
            {
                assignee = await _userManager.FindByIdAsync(dto.AssignedUserId.Trim());
                if (assignee != null)
                {
                    attendant = assignee.FullName;
                }
            }

            // Update room status to Cleaning only if currently Available (avoid overwriting Occupied/Maintenance/Blocked)
            if (string.Equals(room.Status, Statuses.Available, StringComparison.OrdinalIgnoreCase))
            {
                room.Status = Statuses.Cleaning;
                room.UpdatedAt = DateTime.UtcNow;
            }

            var task = new HousekeepingTask
            {
                RoomId = room.Id,
                RoomNumber = room.RoomNumber,
                RoomCategory = room.Category ?? "Standard",
                Priority = priority,
                Status = "Pending",
                AssignedAttendant = attendant,
                AssignedUserId = assignee?.Id,
                AssignedByUserId = caller.UserId,
                Notes = dto.Notes?.Trim(),
                DueTime = dueTime,
                IsOverdue = false,
                CreatedAt = DateTime.UtcNow
            };

            if (assignee != null)
            {
                var staffTask = new StaffTask
                {
                    Title = $"Housekeeping Room #{room.RoomNumber} ({room.Category})",
                    Description = string.IsNullOrWhiteSpace(dto.Notes) ? $"Clean and inspect Room #{room.RoomNumber} (Due {dueTime})." : dto.Notes.Trim(),
                    Category = "Housekeeping",
                    Priority = priority,
                    Status = "Pending",
                    DepartmentId = assignee.DepartmentId ?? caller.DepartmentId,
                    AssignedToUserId = assignee.Id,
                    AssignedByUserId = caller.UserId,
                    LinkedEntityType = "HousekeepingTask",
                    LinkedEntityId = task.Id.ToString(),
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                };
                _context.StaffTasks.Add(staffTask);
                task.StaffTaskId = staffTask.Id;
            }

            _context.HousekeepingTasks.Add(task);
            await _context.SaveChangesAsync(cancellationToken);

            if (assignee != null)
            {
                await _notificationDispatcher.DispatchToUserAsync(
                    assignee.Id,
                    new NotificationDispatchRequest(
                        Title: $"Assigned Cleaning Task: Room #{room.RoomNumber}",
                        Message: $"Priority: {priority}. {(string.IsNullOrWhiteSpace(dto.Notes) ? $"Assigned by {caller.FullName}." : dto.Notes.Trim())}",
                        Type: "task",
                        Link: "/pms/tasks/assigned"
                    ),
                    NotificationCategory.General,
                    saveToDatabase: true,
                    cancellationToken: cancellationToken);
            }

            await _auditService.LogAsync(
                action: "CreateHousekeepingTask",
                category: "Housekeeping",
                entityName: "HousekeepingTask",
                entityId: task.Id.ToString(),
                details: $"Created cleaning task for Room #{room.RoomNumber} ({priority} priority, assigned to {attendant})"
            );

            await _hubContext.Clients.Group(DashboardHub.GroupName).SendAsync("RoomStatusChanged", new
            {
                roomId = room.Id,
                roomNumber = room.RoomNumber,
                status = room.Status
            }, cancellationToken);

            return CreatedAtAction(nameof(GetTasks), new { id = task.Id }, task);
        }

        // =========================================================================
        // 4. UPDATE TASK STATUS (ADVANCE CLEANING WORKFLOW)
        // =========================================================================
        public sealed class UpdateTaskStatusDto
        {
            [Required]
            public string Status { get; set; } = string.Empty; // Pending, InProgress, Inspection, Clean
        }

        [HttpPatch("tasks/{id:guid}/status")]
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelServiceManager},{Roles.Staff}")]
        public async Task<IActionResult> UpdateStatus(
            Guid id,
            [FromBody] UpdateTaskStatusDto dto,
            CancellationToken cancellationToken)
        {
            var (allowed, _) = await EnsureHousekeepingAccessAsync(cancellationToken);
            if (!allowed) return Forbid();

            var task = await _context.HousekeepingTasks
                .Include(t => t.Room)
                .FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

            if (task is null)
            {
                return NotFound(new { message = "Cleaning task not found." });
            }

            var nextStatus = dto.Status.Trim();
            task.Status = nextStatus;

            if (task.StaffTaskId.HasValue)
            {
                var linkedStaffTask = await _context.StaffTasks.FirstOrDefaultAsync(st => st.Id == task.StaffTaskId.Value, cancellationToken);
                if (linkedStaffTask != null)
                {
                    linkedStaffTask.Status = nextStatus.Equals("Clean", StringComparison.OrdinalIgnoreCase)
                        ? "Done"
                        : nextStatus.Equals("Pending", StringComparison.OrdinalIgnoreCase)
                            ? "Pending"
                            : "InProgress";
                    linkedStaffTask.CompletedAt = linkedStaffTask.Status == "Done" ? DateTime.UtcNow : null;
                    linkedStaffTask.UpdatedAt = DateTime.UtcNow;
                }
            }

            if (task.Room != null)
            {
                var roomIsProtected =
                    string.Equals(task.Room.Status, Statuses.Occupied, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(task.Room.Status, Statuses.Maintenance, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(task.Room.Status, Statuses.Blocked, StringComparison.OrdinalIgnoreCase);

                if (nextStatus.Equals("Clean", StringComparison.OrdinalIgnoreCase))
                {
                    task.CompletedAt = DateTime.UtcNow;
                    if (!roomIsProtected && string.Equals(task.Room.Status, Statuses.Cleaning, StringComparison.OrdinalIgnoreCase))
                    {
                        var hasBlockingMaint = await _context.MaintenanceWorkOrders.AnyAsync(
                            w => w.RoomId == task.Room.Id &&
                                 w.Status != "Completed" && w.Status != "Resolved" && w.Status != "Closed" &&
                                 (w.Severity == "Critical" || w.Severity == "High"),
                            cancellationToken);
                        if (!hasBlockingMaint)
                        {
                            task.Room.Status = Statuses.Available;
                            task.Room.UpdatedAt = DateTime.UtcNow;
                        }
                    }
                }
                else if (nextStatus.Equals("Inspection", StringComparison.OrdinalIgnoreCase) ||
                         nextStatus.Equals("InProgress", StringComparison.OrdinalIgnoreCase) ||
                         nextStatus.Equals("Pending", StringComparison.OrdinalIgnoreCase))
                {
                    task.CompletedAt = null;
                    if (!roomIsProtected && string.Equals(task.Room.Status, Statuses.Available, StringComparison.OrdinalIgnoreCase))
                    {
                        task.Room.Status = Statuses.Cleaning;
                        task.Room.UpdatedAt = DateTime.UtcNow;
                    }
                }
            }

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                action: "UpdateHousekeepingStatus",
                category: "Housekeeping",
                entityName: "HousekeepingTask",
                entityId: task.Id.ToString(),
                details: $"Cleaning task for Room #{task.RoomNumber} updated to '{nextStatus}'"
            );

            if (task.Room != null)
            {
                await _hubContext.Clients.Group(DashboardHub.GroupName).SendAsync("RoomStatusChanged", new
                {
                    roomId = task.Room.Id,
                    roomNumber = task.Room.RoomNumber,
                    status = task.Room.Status
                }, cancellationToken);
            }

            return Ok(task);
        }

        // =========================================================================
        // 5. ASSIGN ATTENDANT
        // =========================================================================
        public sealed class AssignAttendantDto
        {
            public string AttendantName { get; set; } = string.Empty;
            public string? UserId { get; set; }
        }

        [HttpPatch("tasks/{id:guid}/assign")]
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelServiceManager},{Roles.Staff}")]
        public async Task<IActionResult> AssignAttendant(
            Guid id,
            [FromBody] AssignAttendantDto dto,
            CancellationToken cancellationToken)
        {
            var (allowed, caller) = await EnsureHousekeepingAccessAsync(cancellationToken);
            if (!allowed || caller is null) return Forbid();

            var task = await _context.HousekeepingTasks.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
            if (task is null)
            {
                return NotFound(new { message = "Cleaning task not found." });
            }

            ApplicationUser? assignee = null;
            if (!string.IsNullOrWhiteSpace(dto.UserId))
            {
                assignee = await _userManager.FindByIdAsync(dto.UserId.Trim());
            }

            task.AssignedAttendant = assignee?.FullName ?? (string.IsNullOrWhiteSpace(dto.AttendantName) ? "Housekeeping Staff" : dto.AttendantName.Trim());
            task.AssignedUserId = assignee?.Id;
            task.AssignedByUserId = caller.UserId;

            if (assignee != null)
            {
                StaffTask? staffTask = task.StaffTaskId.HasValue
                    ? await _context.StaffTasks.FirstOrDefaultAsync(st => st.Id == task.StaffTaskId.Value, cancellationToken)
                    : null;

                if (staffTask is null)
                {
                    staffTask = new StaffTask
                    {
                        Title = $"Housekeeping Room #{task.RoomNumber} ({task.RoomCategory})",
                        Description = task.Notes ?? $"Assigned room cleaning task (Due {task.DueTime}).",
                        Category = "Housekeeping",
                        Priority = task.Priority,
                        Status = task.Status.Equals("Clean", StringComparison.OrdinalIgnoreCase) ? "Done" : "Pending",
                        DepartmentId = assignee.DepartmentId ?? caller.DepartmentId,
                        AssignedToUserId = assignee.Id,
                        AssignedByUserId = caller.UserId,
                        LinkedEntityType = "HousekeepingTask",
                        LinkedEntityId = task.Id.ToString(),
                        CreatedAt = DateTime.UtcNow,
                        UpdatedAt = DateTime.UtcNow
                    };
                    _context.StaffTasks.Add(staffTask);
                    task.StaffTaskId = staffTask.Id;
                }
                else
                {
                    staffTask.AssignedToUserId = assignee.Id;
                    staffTask.AssignedByUserId = caller.UserId;
                    staffTask.UpdatedAt = DateTime.UtcNow;
                }
            }

            await _context.SaveChangesAsync(cancellationToken);

            if (assignee != null)
            {
                await _notificationDispatcher.DispatchToUserAsync(
                    assignee.Id,
                    new NotificationDispatchRequest(
                        Title: $"Task Assigned: Clean Room #{task.RoomNumber}",
                        Message: $"Assigned to you by {caller.FullName}. Priority: {task.Priority}, Due: {task.DueTime}.",
                        Type: "task",
                        Link: "/pms/tasks/assigned"
                    ),
                    NotificationCategory.General,
                    saveToDatabase: true,
                    cancellationToken: cancellationToken);
            }

            return Ok(task);
        }

        // =========================================================================
        // 6. SUPERVISOR INSPECTION
        // =========================================================================
        public sealed class InspectTaskDto
        {
            public bool Passed { get; set; }
            public string? Notes { get; set; }
        }

        [HttpPost("tasks/{id:guid}/inspect")]
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelServiceManager},{Roles.Staff}")]
        public async Task<IActionResult> InspectTask(
            Guid id,
            [FromBody] InspectTaskDto dto,
            CancellationToken cancellationToken)
        {
            var (allowed, _) = await EnsureHousekeepingAccessAsync(cancellationToken);
            if (!allowed) return Forbid();

            var task = await _context.HousekeepingTasks
                .Include(t => t.Room)
                .FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

            if (task is null)
            {
                return NotFound(new { message = "Cleaning task not found." });
            }

            var roomProtected = task.Room != null && (
                string.Equals(task.Room.Status, Statuses.Occupied, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(task.Room.Status, Statuses.Maintenance, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(task.Room.Status, Statuses.Blocked, StringComparison.OrdinalIgnoreCase));

            if (dto.Passed)
            {
                task.Status = "Clean";
                task.CompletedAt = DateTime.UtcNow;
                if (task.Room != null && !roomProtected && string.Equals(task.Room.Status, Statuses.Cleaning, StringComparison.OrdinalIgnoreCase))
                {
                    var hasBlockingMaint = await _context.MaintenanceWorkOrders.AnyAsync(
                        w => w.RoomId == task.Room.Id &&
                             w.Status != "Completed" && w.Status != "Resolved" && w.Status != "Closed" &&
                             (w.Severity == "Critical" || w.Severity == "High"),
                        cancellationToken);
                    if (!hasBlockingMaint)
                    {
                        task.Room.Status = Statuses.Available;
                        task.Room.UpdatedAt = DateTime.UtcNow;
                    }
                }
            }
            else
            {
                task.Status = "Pending";
                task.CompletedAt = null;
                task.Priority = "Urgent"; // Rework required
                if (task.Room != null && !roomProtected && string.Equals(task.Room.Status, Statuses.Available, StringComparison.OrdinalIgnoreCase))
                {
                    task.Room.Status = Statuses.Cleaning;
                    task.Room.UpdatedAt = DateTime.UtcNow;
                }
            }

            if (task.StaffTaskId.HasValue)
            {
                var st = await _context.StaffTasks.FirstOrDefaultAsync(x => x.Id == task.StaffTaskId.Value, cancellationToken);
                if (st != null)
                {
                    st.Status = dto.Passed ? "Done" : "Pending";
                    st.CompletedAt = dto.Passed ? DateTime.UtcNow : null;
                    st.UpdatedAt = DateTime.UtcNow;
                }
            }

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                action: "InspectHousekeepingTask",
                category: "Housekeeping",
                entityName: "HousekeepingTask",
                entityId: task.Id.ToString(),
                details: $"Supervisor inspection for Room #{task.RoomNumber}: {(dto.Passed ? "PASSED (Room Available)" : $"FAILED (Rework Requested: {dto.Notes})")}"
            );

            if (task.Room != null)
            {
                await _hubContext.Clients.Group(DashboardHub.GroupName).SendAsync("RoomStatusChanged", new
                {
                    roomId = task.Room.Id,
                    roomNumber = task.Room.RoomNumber,
                    status = task.Room.Status
                }, cancellationToken);
            }

            return Ok(new
            {
                task,
                message = dto.Passed ? "Inspection approved. Room is now Available." : "Inspection rejected. Task returned to Pending queue."
            });
        }

        // =========================================================================
        // 7. BATCH ASSIGN ATTENDANT
        // =========================================================================
        public sealed class BatchAssignTasksDto
        {
            [Required]
            public List<Guid> TaskIds { get; set; } = [];

            [Required]
            public string AttendantName { get; set; } = string.Empty;

            public string? UserId { get; set; }
        }

        [HttpPost("batch-assign")]
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelServiceManager},{Roles.Staff}")]
        public async Task<IActionResult> BatchAssign(
            [FromBody] BatchAssignTasksDto dto,
            CancellationToken cancellationToken)
        {
            var (allowed, _) = await EnsureHousekeepingAccessAsync(cancellationToken);
            if (!allowed) return Forbid();
            if (dto.TaskIds == null || dto.TaskIds.Count == 0)
            {
                return BadRequest(new { message = "No tasks provided for assignment." });
            }

            ApplicationUser? assignee = null;
            if (!string.IsNullOrWhiteSpace(dto.UserId))
            {
                assignee = await _userManager.FindByIdAsync(dto.UserId.Trim());
            }

            var resolvedName = assignee?.FullName ?? dto.AttendantName.Trim();

            var tasks = await _context.HousekeepingTasks
                .Where(t => dto.TaskIds.Contains(t.Id))
                .ToListAsync(cancellationToken);

            var linkedStaffTaskIds = tasks
                .Where(t => t.StaffTaskId.HasValue)
                .Select(t => t.StaffTaskId!.Value)
                .Distinct()
                .ToList();

            var linkedStaffTasks = linkedStaffTaskIds.Count > 0
                ? await _context.StaffTasks.Where(st => linkedStaffTaskIds.Contains(st.Id)).ToDictionaryAsync(st => st.Id, cancellationToken)
                : new Dictionary<Guid, StaffTask>();

            foreach (var t in tasks)
            {
                t.AssignedAttendant = resolvedName;
                if (assignee != null)
                {
                    t.AssignedUserId = assignee.Id;
                }

                if (t.StaffTaskId.HasValue && linkedStaffTasks.TryGetValue(t.StaffTaskId.Value, out var st) && assignee != null)
                {
                    st.AssignedToUserId = assignee.Id;
                    st.UpdatedAt = DateTime.UtcNow;
                }
            }

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                action: "BatchAssignHousekeeping",
                category: "Housekeeping",
                entityName: "HousekeepingTask",
                entityId: tasks.FirstOrDefault()?.Id.ToString() ?? string.Empty,
                details: $"Assigned {tasks.Count} housekeeping task(s) to {resolvedName}"
            );

            return Ok(new { message = $"Successfully assigned {tasks.Count} task(s) to {resolvedName}." });
        }

        // =========================================================================
        // 8. LIST ACTIVE HOUSEKEEPING ATTENDANTS
        // =========================================================================
        [HttpGet("staff")]
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelServiceManager},{Roles.Staff}")]
        public async Task<IActionResult> GetHousekeepingStaff(CancellationToken cancellationToken)
        {
            var (allowed, _) = await EnsureHousekeepingAccessAsync(cancellationToken);
            if (!allowed) return Forbid();

            var staff = await _context.StaffMembers
                .AsNoTracking()
                .Include(s => s.Department)
                .Where(s => s.Department != null &&
                            (s.Department.ScopeKey == DepartmentScopes.Housekeeping ||
                             s.Department.Name.Contains("Housekeeping") ||
                             s.Department.Name.Contains("Hotel")) &&
                            s.Status == "Active")
                .OrderBy(s => s.FirstName)
                .Select(s => new
                {
                    s.Id,
                    s.StaffCode,
                    s.UserId,
                    FullName = s.FirstName + " " + s.LastName,
                    s.Email,
                    s.Phone,
                    s.Shift
                })
                .ToListAsync(cancellationToken);

            return Ok(staff);
        }

        // =========================================================================
        // 8.1 GUEST HOUSEKEEPING REQUESTS VIEW
        // =========================================================================
        [HttpGet("guest-requests")]
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelServiceManager},{Roles.Staff}")]
        public async Task<IActionResult> GetGuestRequests(CancellationToken cancellationToken)
        {
            var (allowed, _) = await EnsureHousekeepingAccessAsync(cancellationToken);
            if (!allowed) return Forbid();

            var requests = await _context.HousekeepingTasks
                .AsNoTracking()
                .Where(t => t.Notes != null && t.Notes.Contains("[Guest Request"))
                .OrderByDescending(t => t.CreatedAt)
                .Take(100)
                .ToListAsync(cancellationToken);

            return Ok(requests);
        }

        // =========================================================================
        // 8.2 LOST & FOUND REGISTRY
        // =========================================================================
        public sealed class CreateLostAndFoundDto
        {
            [Required, MaxLength(180)]
            public string ItemName { get; set; } = string.Empty;

            [MaxLength(800)]
            public string? Description { get; set; }

            [Required, MaxLength(150)]
            public string LocationFound { get; set; } = string.Empty;

            public Guid? RoomId { get; set; }

            [MaxLength(150)]
            public string? FoundByName { get; set; }

            public DateTime? DateFound { get; set; }

            [MaxLength(500)]
            public string? Notes { get; set; }
        }

        public sealed class UpdateLostAndFoundDto
        {
            [Required, MaxLength(40)]
            public string Status { get; set; } = "Stored"; // Stored | Claimed | Disposed

            [MaxLength(150)]
            public string? ClaimedByGuestName { get; set; }

            [MaxLength(150)]
            public string? ClaimedByContact { get; set; }

            [MaxLength(500)]
            public string? Notes { get; set; }
        }

        [HttpGet("lost-and-found")]
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelServiceManager},{Roles.Staff}")]
        public async Task<IActionResult> GetLostAndFound([FromQuery] string? status, [FromQuery] string? search, CancellationToken cancellationToken)
        {
            var (allowed, _) = await EnsureHousekeepingAccessAsync(cancellationToken);
            if (!allowed) return Forbid();

            var query = _context.LostAndFoundItems.AsNoTracking().AsQueryable();

            if (!string.IsNullOrWhiteSpace(status) && !status.Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(i => i.Status.ToLower() == status.Trim().ToLower());
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                query = query.Where(i =>
                    i.ItemName.ToLower().Contains(term) ||
                    i.LocationFound.ToLower().Contains(term) ||
                    (i.ClaimedByGuestName != null && i.ClaimedByGuestName.ToLower().Contains(term)));
            }

            var items = await query.OrderByDescending(i => i.DateFound).Take(150).ToListAsync(cancellationToken);
            return Ok(items);
        }

        [HttpPost("lost-and-found")]
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelServiceManager},{Roles.Staff}")]
        public async Task<IActionResult> CreateLostAndFound([FromBody] CreateLostAndFoundDto dto, CancellationToken cancellationToken)
        {
            var (allowed, caller) = await EnsureHousekeepingAccessAsync(cancellationToken);
            if (!allowed || caller is null) return Forbid();

            var item = new LostAndFoundItem
            {
                ItemName = dto.ItemName.Trim(),
                Description = dto.Description?.Trim(),
                LocationFound = dto.LocationFound.Trim(),
                RoomId = dto.RoomId,
                FoundByName = string.IsNullOrWhiteSpace(dto.FoundByName) ? caller.FullName : dto.FoundByName.Trim(),
                FoundByUserId = caller.UserId,
                DateFound = dto.DateFound ?? DateTime.UtcNow,
                Status = "Stored",
                Notes = dto.Notes?.Trim()
            };

            _context.LostAndFoundItems.Add(item);
            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                action: "CreateLostAndFound",
                category: "Housekeeping",
                entityName: "LostAndFoundItem",
                entityId: item.Id.ToString(),
                details: $"Logged found item '{item.ItemName}' at {item.LocationFound}"
            );

            return Ok(item);
        }

        [HttpPatch("lost-and-found/{id:guid}")]
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelServiceManager},{Roles.Staff}")]
        public async Task<IActionResult> UpdateLostAndFound(Guid id, [FromBody] UpdateLostAndFoundDto dto, CancellationToken cancellationToken)
        {
            var (allowed, _) = await EnsureHousekeepingAccessAsync(cancellationToken);
            if (!allowed) return Forbid();

            var item = await _context.LostAndFoundItems.FirstOrDefaultAsync(i => i.Id == id, cancellationToken);
            if (item is null) return NotFound(new { message = "Lost & Found item not found." });

            item.Status = dto.Status.Trim();
            if (item.Status.Equals("Claimed", StringComparison.OrdinalIgnoreCase))
            {
                item.ClaimedByGuestName = dto.ClaimedByGuestName?.Trim();
                item.ClaimedByContact = dto.ClaimedByContact?.Trim();
                item.ClaimedAt ??= DateTime.UtcNow;
            }
            if (dto.Notes is not null) item.Notes = dto.Notes.Trim();
            item.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                action: "UpdateLostAndFound",
                category: "Housekeeping",
                entityName: "LostAndFoundItem",
                entityId: item.Id.ToString(),
                details: $"Updated Lost & Found '{item.ItemName}' to status '{item.Status}'"
            );

            return Ok(item);
        }

        [HttpDelete("lost-and-found/{id:guid}")]
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelServiceManager}")]
        public async Task<IActionResult> DeleteLostAndFound(Guid id, CancellationToken cancellationToken)
        {
            var item = await _context.LostAndFoundItems.FirstOrDefaultAsync(i => i.Id == id, cancellationToken);
            if (item is null) return NotFound(new { message = "Lost & Found item not found." });

            var itemName = item.ItemName;
            _context.LostAndFoundItems.Remove(item);
            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                action: "DeleteLostAndFound",
                category: "Housekeeping",
                entityName: "LostAndFoundItem",
                entityId: id.ToString(),
                details: $"Deleted Lost & Found record '{itemName}'"
            );

            return NoContent();
        }

        // =========================================================================
        // 9. GUEST IN-ROOM SERVICE & CLEANING REQUEST
        // =========================================================================
        public sealed class GuestServiceRequestDto
        {
            [Required]
            public string Type { get; set; } = "Housekeeping"; // "Housekeeping" | "Amenity" | "Maintenance"

            [Required]
            [MaxLength(200)]
            public string Title { get; set; } = string.Empty;

            [MaxLength(500)]
            public string? Details { get; set; }

            public string? Urgency { get; set; } = "Normal"; // "Normal" | "Urgent"
        }

        [HttpPost("guest-request")]
        [Authorize]
        public async Task<IActionResult> SubmitGuestRequest(
            [FromBody] GuestServiceRequestDto dto,
            CancellationToken cancellationToken)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user is null)
            {
                return Unauthorized();
            }

            var today = DateOnly.FromDateTime(BdTimeHelper.NowBd());

            // Find guest active in-house booking (strictly CheckedIn)
            var activeBooking = await _context.Bookings
                .Include(b => b.Room)
                .Where(b => b.UserId == user.Id &&
                            b.Status == BookingStatus.CheckedIn &&
                            b.CheckInDate <= today && b.CheckOutDate >= today)
                .OrderByDescending(b => b.CheckInDate)
                .FirstOrDefaultAsync(cancellationToken);

            if (activeBooking is null || activeBooking.Room is null)
            {
                return BadRequest(new { message = "No active in-house reservation found to submit room service requests." });
            }

            var room = activeBooking.Room;
            var isUrgent = string.Equals(dto.Urgency, "Urgent", StringComparison.OrdinalIgnoreCase);

            if (dto.Type.Equals("Maintenance", StringComparison.OrdinalIgnoreCase))
            {
                // Create maintenance work order
                var workOrder = new MaintenanceWorkOrder
                {
                    RoomId = room.Id,
                    Location = $"Room #{room.RoomNumber}",
                    Title = dto.Title.Trim(),
                    Description = $"[Guest Request from {user.FullName}] {dto.Details?.Trim()}",
                    Severity = isUrgent ? "High" : "Medium",
                    Status = "Open",
                    AssignedTechnician = "Maintenance Staff",
                    ReportedAt = DateTime.UtcNow
                };

                _context.MaintenanceWorkOrders.Add(workOrder);

                _context.Notifications.Add(new Notification
                {
                    Title = $"Guest Maintenance Request: Room #{room.RoomNumber}",
                    Message = $"{user.FullName} reported in Room #{room.RoomNumber}: {dto.Title}",
                    Type = "maintenance",
                    Link = "/pms/maintenance/work-orders",
                    TargetRole = Roles.HotelServiceManager,
                    CreatedAt = DateTime.UtcNow
                });
            }
            else
            {
                // Create Housekeeping / Amenity task
                var dueTime = BdTimeHelper.FormatFutureBdTime(TimeSpan.FromMinutes(isUrgent ? 30 : 60));
                var task = new HousekeepingTask
                {
                    RoomId = room.Id,
                    RoomNumber = room.RoomNumber,
                    RoomCategory = room.Category ?? "Standard",
                    Priority = isUrgent ? "Urgent" : "High",
                    Status = "Pending",
                    AssignedAttendant = "Housekeeping Staff",
                    Notes = $"[Guest Request from {user.FullName}: {dto.Title.Trim()}] {dto.Details?.Trim()}".Trim(),
                    DueTime = dueTime,
                    CreatedAt = DateTime.UtcNow
                };

                _context.HousekeepingTasks.Add(task);

                _context.Notifications.Add(new Notification
                {
                    Title = $"Guest Room Service: Room #{room.RoomNumber}",
                    Message = $"{user.FullName} requested in Room #{room.RoomNumber}: {dto.Title} ({(dto.Details ?? "Amenity/Cleaning")})",
                    Type = "housekeeping",
                    Link = "/pms/housekeeping/tasks",
                    TargetRole = Roles.HotelServiceManager,
                    CreatedAt = DateTime.UtcNow
                });
            }

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                action: "GuestRoomServiceRequest",
                category: "RoomService",
                entityName: "Booking",
                entityId: activeBooking.Id.ToString(),
                details: $"Guest {user.FullName} (Room #{room.RoomNumber}) submitted {dto.Type} request: '{dto.Title}'"
            );

            return Ok(new
            {
                message = "Your request has been received by our guest services team. Staff will attend to your room shortly.",
                roomNumber = room.RoomNumber,
                title = dto.Title
            });
        }
    }
}
