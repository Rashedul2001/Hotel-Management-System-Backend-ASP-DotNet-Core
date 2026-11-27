using System.ComponentModel.DataAnnotations;
using Hotel_Management_System_Backend_dotNet.Common.Constants;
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
        UserManager<ApplicationUser> userManager) : ControllerBase
    {
        private readonly ApplicationDbContext _context = context;
        private readonly IAuditService _auditService = auditService;
        private readonly IHubContext<DashboardHub> _hubContext = hubContext;
        private readonly UserManager<ApplicationUser> _userManager = userManager;

        // =========================================================================
        // 1. DASHBOARD & KPIS
        // =========================================================================
        [HttpGet("dashboard")]
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelService},{Roles.FrontDesk},{Roles.Staff}")]
        public async Task<IActionResult> GetDashboard(CancellationToken cancellationToken)
        {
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
                .Where(s => s.Department != null && s.Department.Name.Contains("Housekeeping") && s.Status == "Active")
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
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelService},{Roles.FrontDesk},{Roles.Staff}")]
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

            public string? DueTime { get; set; }
        }

        [HttpPost("tasks")]
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelService},{Roles.FrontDesk},{Roles.Staff}")]
        public async Task<IActionResult> CreateTask(
            [FromBody] CreateHousekeepingTaskDto dto,
            CancellationToken cancellationToken)
        {
            var room = await _context.Rooms.FirstOrDefaultAsync(r => r.Id == dto.RoomId, cancellationToken);
            if (room is null)
            {
                return NotFound(new { message = "Room not found." });
            }

            var priority = !string.IsNullOrWhiteSpace(dto.Priority) ? dto.Priority.Trim() : "Normal";
            var attendant = !string.IsNullOrWhiteSpace(dto.AssignedAttendant) ? dto.AssignedAttendant.Trim() : "Housekeeping Staff";
            var dueTime = !string.IsNullOrWhiteSpace(dto.DueTime) ? dto.DueTime.Trim() : DateTime.UtcNow.AddHours(2).ToString("HH:mm");

            // Update room status to Cleaning
            room.Status = Statuses.Cleaning;
            room.UpdatedAt = DateTime.UtcNow;

            var task = new HousekeepingTask
            {
                RoomId = room.Id,
                RoomNumber = room.RoomNumber,
                RoomCategory = room.Category ?? "Standard",
                Priority = priority,
                Status = "Pending",
                AssignedAttendant = attendant,
                DueTime = dueTime,
                IsOverdue = false,
                CreatedAt = DateTime.UtcNow
            };

            _context.HousekeepingTasks.Add(task);
            await _context.SaveChangesAsync(cancellationToken);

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
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelService},{Roles.FrontDesk},{Roles.Staff}")]
        public async Task<IActionResult> UpdateStatus(
            Guid id,
            [FromBody] UpdateTaskStatusDto dto,
            CancellationToken cancellationToken)
        {
            var task = await _context.HousekeepingTasks
                .Include(t => t.Room)
                .FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

            if (task is null)
            {
                return NotFound(new { message = "Cleaning task not found." });
            }

            var nextStatus = dto.Status.Trim();
            task.Status = nextStatus;

            if (task.Room != null)
            {
                if (nextStatus.Equals("Clean", StringComparison.OrdinalIgnoreCase))
                {
                    task.CompletedAt = DateTime.UtcNow;
                    task.Room.Status = Statuses.Available;
                    task.Room.UpdatedAt = DateTime.UtcNow;
                }
                else if (nextStatus.Equals("Inspection", StringComparison.OrdinalIgnoreCase) ||
                         nextStatus.Equals("InProgress", StringComparison.OrdinalIgnoreCase) ||
                         nextStatus.Equals("Pending", StringComparison.OrdinalIgnoreCase))
                {
                    task.Room.Status = Statuses.Cleaning;
                    task.Room.UpdatedAt = DateTime.UtcNow;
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
            [Required]
            public string AttendantName { get; set; } = string.Empty;
        }

        [HttpPatch("tasks/{id:guid}/assign")]
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelService},{Roles.FrontDesk},{Roles.Staff}")]
        public async Task<IActionResult> AssignAttendant(
            Guid id,
            [FromBody] AssignAttendantDto dto,
            CancellationToken cancellationToken)
        {
            var task = await _context.HousekeepingTasks.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
            if (task is null)
            {
                return NotFound(new { message = "Cleaning task not found." });
            }

            task.AssignedAttendant = dto.AttendantName.Trim();
            await _context.SaveChangesAsync(cancellationToken);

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
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelService},{Roles.FrontDesk},{Roles.Staff}")]
        public async Task<IActionResult> InspectTask(
            Guid id,
            [FromBody] InspectTaskDto dto,
            CancellationToken cancellationToken)
        {
            var task = await _context.HousekeepingTasks
                .Include(t => t.Room)
                .FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

            if (task is null)
            {
                return NotFound(new { message = "Cleaning task not found." });
            }

            if (dto.Passed)
            {
                task.Status = "Clean";
                task.CompletedAt = DateTime.UtcNow;
                if (task.Room != null)
                {
                    task.Room.Status = Statuses.Available;
                    task.Room.UpdatedAt = DateTime.UtcNow;
                }
            }
            else
            {
                task.Status = "Pending";
                task.Priority = "Urgent"; // Rework required
                if (task.Room != null)
                {
                    task.Room.Status = Statuses.Cleaning;
                    task.Room.UpdatedAt = DateTime.UtcNow;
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
        }

        [HttpPost("batch-assign")]
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelService},{Roles.FrontDesk},{Roles.Staff}")]
        public async Task<IActionResult> BatchAssign(
            [FromBody] BatchAssignTasksDto dto,
            CancellationToken cancellationToken)
        {
            if (dto.TaskIds == null || dto.TaskIds.Count == 0)
            {
                return BadRequest(new { message = "No tasks provided for assignment." });
            }

            var tasks = await _context.HousekeepingTasks
                .Where(t => dto.TaskIds.Contains(t.Id))
                .ToListAsync(cancellationToken);

            foreach (var t in tasks)
            {
                t.AssignedAttendant = dto.AttendantName.Trim();
            }

            await _context.SaveChangesAsync(cancellationToken);

            return Ok(new { message = $"Successfully assigned {tasks.Count} task(s) to {dto.AttendantName}." });
        }

        // =========================================================================
        // 8. LIST ACTIVE HOUSEKEEPING ATTENDANTS
        // =========================================================================
        [HttpGet("staff")]
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelService},{Roles.FrontDesk},{Roles.Staff}")]
        public async Task<IActionResult> GetHousekeepingStaff(CancellationToken cancellationToken)
        {
            var staff = await _context.StaffMembers
                .AsNoTracking()
                .Include(s => s.Department)
                .Where(s => s.Department != null && s.Department.Name.Contains("Housekeeping") && s.Status == "Active")
                .OrderBy(s => s.FirstName)
                .Select(s => new
                {
                    s.Id,
                    s.StaffCode,
                    FullName = s.FirstName + " " + s.LastName,
                    s.Email,
                    s.Phone,
                    s.Shift
                })
                .ToListAsync(cancellationToken);

            return Ok(staff);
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

            var today = DateOnly.FromDateTime(DateTime.UtcNow);

            // Find guest active in-house booking
            var activeBooking = await _context.Bookings
                .Include(b => b.Room)
                .Where(b => b.UserId == user.Id &&
                            (b.Status == BookingStatus.Confirmed || b.Status == BookingStatus.CheckedIn) &&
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
                    TargetRole = Roles.HotelService,
                    CreatedAt = DateTime.UtcNow
                });
            }
            else
            {
                // Create Housekeeping / Amenity task
                var dueTime = DateTime.UtcNow.AddMinutes(isUrgent ? 30 : 60).ToString("HH:mm");
                var task = new HousekeepingTask
                {
                    RoomId = room.Id,
                    RoomNumber = room.RoomNumber,
                    RoomCategory = room.Category ?? "Standard",
                    Priority = isUrgent ? "Urgent" : "High",
                    Status = "Pending",
                    AssignedAttendant = "Housekeeping Staff",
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
                    TargetRole = Roles.HotelService,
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
