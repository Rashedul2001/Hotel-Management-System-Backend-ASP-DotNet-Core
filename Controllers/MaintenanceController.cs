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
    public class MaintenanceController(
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

        private async Task<(bool Allowed, PmsCallerContext? Caller)> EnsureMaintenanceAccessAsync(CancellationToken ct)
        {
            var caller = await _pmsAccessService.GetCallerContextAsync(User, ct);
            if (caller is null) return (false, null);
            if (caller.IsAdmin || caller.IsHotelServiceManager) return (true, caller);
            if (caller.IsStaff &&
                (caller.CanAccessDepartmentScope("Maintenance") ||
                 caller.CanAccessDepartmentScope("Engineering")))
            {
                return (true, caller);
            }
            return (false, caller);
        }

        // =========================================================================
        // 1. DASHBOARD OVERVIEW & KPIS
        // =========================================================================
        [HttpGet("dashboard")]
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelServiceManager},{Roles.Staff}")]
        public async Task<IActionResult> GetDashboard(CancellationToken cancellationToken)
        {
            var (allowed, _) = await EnsureMaintenanceAccessAsync(cancellationToken);
            if (!allowed) return Forbid();
            var workOrders = await _context.MaintenanceWorkOrders
                .Include(w => w.Room)
                .AsNoTracking()
                .OrderByDescending(w => w.ReportedAt)
                .ToListAsync(cancellationToken);

            var totalOrders = workOrders.Count;
            var openOrders = workOrders.Count(w => w.Status == "Open");
            var inProgressOrders = workOrders.Count(w => w.Status == "InProgress");
            var pendingPartsOrders = workOrders.Count(w => w.Status == "PendingParts");
            var resolvedOrders = workOrders.Count(w => w.Status == "Resolved");

            // Severity counts
            var criticalOrders = workOrders.Count(w => w.Severity == "Critical" && w.Status != "Resolved");
            var highOrders = workOrders.Count(w => w.Severity == "High" && w.Status != "Resolved");
            var mediumOrders = workOrders.Count(w => w.Severity == "Medium" && w.Status != "Resolved");
            var lowOrders = workOrders.Count(w => w.Severity == "Low" && w.Status != "Resolved");

            // Technician workload
            var technicians = await _context.StaffMembers
                .AsNoTracking()
                .Include(s => s.Department)
                .Where(s => s.Department != null &&
                            (s.Department.ScopeKey == DepartmentScopes.Maintenance ||
                             s.Department.Name.Contains("Maintenance")) &&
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

            var technicianWorkload = technicians.Select(t =>
            {
                var assigned = workOrders.Where(w => w.AssignedTechnician.Contains(t.FullName) || t.FullName.Contains(w.AssignedTechnician)).ToList();
                return new
                {
                    t.Id,
                    t.StaffCode,
                    t.FullName,
                    t.Phone,
                    t.Shift,
                    ActiveOrders = assigned.Count(w => w.Status != "Resolved"),
                    ResolvedOrders = assigned.Count(w => w.Status == "Resolved")
                };
            }).ToList();

            var recentOrders = workOrders.Take(10).Select(w => new
            {
                w.Id,
                w.Title,
                w.Location,
                w.RoomId,
                RoomNumber = w.Room?.RoomNumber,
                w.Severity,
                w.Status,
                w.AssignedTechnician,
                w.Description,
                w.ReportedAt,
                w.ResolvedAt
            }).ToList();

            return Ok(new
            {
                summary = new
                {
                    totalOrders,
                    openOrders,
                    inProgressOrders,
                    pendingPartsOrders,
                    resolvedOrders,
                    criticalOrders,
                    highOrders,
                    mediumOrders,
                    lowOrders
                },
                technicianWorkload,
                recentOrders
            });
        }

        // =========================================================================
        // 2. LIST WORK ORDERS (WITH FILTERS & PAGINATION)
        // =========================================================================
        [HttpGet("work-orders")]
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelServiceManager},{Roles.Staff}")]
        public async Task<IActionResult> GetWorkOrders(
            [FromQuery] string? severity,
            [FromQuery] string? status,
            [FromQuery] string? location,
            [FromQuery] Guid? roomId,
            [FromQuery] string? technician,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 50,
            CancellationToken cancellationToken = default)
        {
            var (allowed, _) = await EnsureMaintenanceAccessAsync(cancellationToken);
            if (!allowed) return Forbid();

            var query = _context.MaintenanceWorkOrders
                .Include(w => w.Room)
                .AsNoTracking()
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(severity) && !severity.Equals("All", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(w => w.Severity.ToLower() == severity.ToLower());
            }

            if (!string.IsNullOrWhiteSpace(status) && !status.Equals("All", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(w => w.Status.ToLower() == status.ToLower());
            }

            if (!string.IsNullOrWhiteSpace(location))
            {
                query = query.Where(w => w.Location.ToLower().Contains(location.ToLower()));
            }

            if (roomId.HasValue)
            {
                query = query.Where(w => w.RoomId == roomId.Value);
            }

            if (!string.IsNullOrWhiteSpace(technician) && !technician.Equals("All", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(w => w.AssignedTechnician.ToLower().Contains(technician.ToLower()));
            }

            var totalCount = await query.CountAsync(cancellationToken);

            var orders = await query
                .OrderByDescending(w => w.Severity == "Critical")
                .ThenByDescending(w => w.Severity == "High")
                .ThenByDescending(w => w.ReportedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(w => new
                {
                    w.Id,
                    w.Title,
                    w.Location,
                    w.RoomId,
                    RoomNumber = w.Room != null ? w.Room.RoomNumber : (int?)null,
                    RoomStatus = w.Room != null ? w.Room.Status : null,
                    w.Severity,
                    w.Status,
                    w.AssignedTechnician,
                    w.AssignedUserId,
                    w.EstimatedCost,
                    w.StaffTaskId,
                    w.Description,
                    w.ReportedAt,
                    w.ResolvedAt
                })
                .ToListAsync(cancellationToken);

            return Ok(new
            {
                totalCount,
                page,
                pageSize,
                orders
            });
        }

        // =========================================================================
        // 3. CREATE NEW WORK ORDER
        // =========================================================================
        public sealed class CreateMaintenanceWorkOrderDto
        {
            [Required]
            [MaxLength(200)]
            public string Title { get; set; } = string.Empty;

            [Required]
            [MaxLength(150)]
            public string Location { get; set; } = string.Empty;

            public Guid? RoomId { get; set; }

            public string? Severity { get; set; } = "Medium"; // Critical, High, Medium, Low

            public string? AssignedTechnician { get; set; }

            public string? AssignedUserId { get; set; }

            public decimal? EstimatedCost { get; set; }

            public string? Description { get; set; }
        }

        [HttpPost("work-orders")]
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelServiceManager},{Roles.Staff}")]
        public async Task<IActionResult> CreateWorkOrder(
            [FromBody] CreateMaintenanceWorkOrderDto dto,
            CancellationToken cancellationToken)
        {
            var (allowed, caller) = await EnsureMaintenanceAccessAsync(cancellationToken);
            if (!allowed || caller is null) return Forbid();

            var severity = !string.IsNullOrWhiteSpace(dto.Severity) ? dto.Severity.Trim() : "Medium";
            var technician = !string.IsNullOrWhiteSpace(dto.AssignedTechnician) ? dto.AssignedTechnician.Trim() : "Maintenance Staff";

            ApplicationUser? assignee = null;
            if (!string.IsNullOrWhiteSpace(dto.AssignedUserId))
            {
                assignee = await _userManager.FindByIdAsync(dto.AssignedUserId.Trim());
                if (assignee != null)
                {
                    technician = assignee.FullName;
                }
            }

            Room? room = null;
            if (dto.RoomId.HasValue)
            {
                room = await _context.Rooms.FirstOrDefaultAsync(r => r.Id == dto.RoomId.Value, cancellationToken);
                if (room != null)
                {
                    // Automatic room lock when severity is Critical or High
                    if (string.Equals(severity, "Critical", StringComparison.OrdinalIgnoreCase))
                    {
                        room.Status = Statuses.Blocked;
                        room.UpdatedAt = DateTime.UtcNow;
                    }
                    else if (string.Equals(severity, "High", StringComparison.OrdinalIgnoreCase))
                    {
                        room.Status = Statuses.Maintenance;
                        room.UpdatedAt = DateTime.UtcNow;
                    }
                }
            }

            var workOrder = new MaintenanceWorkOrder
            {
                Title = dto.Title.Trim(),
                Location = dto.Location.Trim(),
                RoomId = dto.RoomId,
                Severity = severity,
                Status = "Open",
                AssignedTechnician = technician,
                AssignedUserId = assignee?.Id,
                AssignedByUserId = caller.UserId,
                EstimatedCost = dto.EstimatedCost,
                Description = dto.Description?.Trim(),
                ReportedAt = DateTime.UtcNow
            };

            if (assignee != null)
            {
                var staffTask = new StaffTask
                {
                    Title = $"Maintenance: {workOrder.Title} ({workOrder.Location})",
                    Description = workOrder.Description ?? $"Severity: {severity} work order at {workOrder.Location}.",
                    Category = "Maintenance",
                    Priority = severity == "Critical" ? "Urgent" : severity,
                    Status = "Pending",
                    DepartmentId = assignee.DepartmentId ?? caller.DepartmentId,
                    AssignedToUserId = assignee.Id,
                    AssignedByUserId = caller.UserId,
                    LinkedEntityType = "MaintenanceWorkOrder",
                    LinkedEntityId = workOrder.Id.ToString(),
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                };
                _context.StaffTasks.Add(staffTask);
                workOrder.StaffTaskId = staffTask.Id;
            }

            _context.MaintenanceWorkOrders.Add(workOrder);

            // Notify staff of new work order
            _context.Notifications.Add(new Notification
            {
                Title = $"New Maintenance Order: {dto.Title}",
                Message = $"Severity: {severity} at {dto.Location}. Assigned to {technician}.",
                Type = "maintenance",
                Link = "/pms/maintenance/work-orders",
                TargetRole = Roles.HotelServiceManager,
                CreatedAt = DateTime.UtcNow
            });

            await _context.SaveChangesAsync(cancellationToken);

            if (assignee != null)
            {
                await _notificationDispatcher.DispatchToUserAsync(
                    assignee.Id,
                    new NotificationDispatchRequest(
                        Title: $"Maintenance Work Order Assigned: {workOrder.Title}",
                        Message: $"Location: {workOrder.Location}. Severity: {severity}. Assigned by {caller.FullName}.",
                        Type: "task",
                        Link: "/pms/tasks/assigned"
                    ),
                    NotificationCategory.General,
                    saveToDatabase: true,
                    cancellationToken: cancellationToken);
            }

            await _auditService.LogAsync(
                action: "CreateMaintenanceWorkOrder",
                category: "Maintenance",
                entityName: "MaintenanceWorkOrder",
                entityId: workOrder.Id.ToString(),
                details: $"Work order created: '{workOrder.Title}' at {workOrder.Location} ({severity} severity, assigned to {technician})"
            );

            if (room != null)
            {
                await _hubContext.Clients.Group(DashboardHub.GroupName).SendAsync("RoomStatusChanged", new
                {
                    roomId = room.Id,
                    roomNumber = room.RoomNumber,
                    status = room.Status
                }, cancellationToken);
            }

            return CreatedAtAction(nameof(GetWorkOrders), new { id = workOrder.Id }, workOrder);
        }

        // =========================================================================
        // 4. GET SINGLE WORK ORDER
        // =========================================================================
        [HttpGet("work-orders/{id:guid}")]
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelServiceManager},{Roles.Staff}")]
        public async Task<IActionResult> GetWorkOrderById(Guid id, CancellationToken cancellationToken)
        {
            var (allowed, _) = await EnsureMaintenanceAccessAsync(cancellationToken);
            if (!allowed) return Forbid();

            var order = await _context.MaintenanceWorkOrders
                .Include(w => w.Room)
                .AsNoTracking()
                .FirstOrDefaultAsync(w => w.Id == id, cancellationToken);

            if (order is null)
            {
                return NotFound(new { message = "Work order not found." });
            }

            return Ok(order);
        }

        // =========================================================================
        // 5. UPDATE STATUS (Open, InProgress, PendingParts, Resolved)
        // =========================================================================
        public sealed class UpdateWorkOrderStatusDto
        {
            [Required]
            public string Status { get; set; } = string.Empty;
        }

        [HttpPatch("work-orders/{id:guid}/status")]
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelServiceManager},{Roles.Staff}")]
        public async Task<IActionResult> UpdateStatus(
            Guid id,
            [FromBody] UpdateWorkOrderStatusDto dto,
            CancellationToken cancellationToken)
        {
            var order = await _context.MaintenanceWorkOrders
                .Include(w => w.Room)
                .FirstOrDefaultAsync(w => w.Id == id, cancellationToken);

            if (order is null)
            {
                return NotFound(new { message = "Work order not found." });
            }

            var (allowed, _) = await EnsureMaintenanceAccessAsync(cancellationToken);
            if (!allowed) return Forbid();

            var nextStatus = dto.Status.Trim();
            order.Status = nextStatus;

            if (order.StaffTaskId.HasValue)
            {
                var st = await _context.StaffTasks.FirstOrDefaultAsync(x => x.Id == order.StaffTaskId.Value, cancellationToken);
                if (st != null)
                {
                    st.Status = nextStatus.Equals("Resolved", StringComparison.OrdinalIgnoreCase)
                        ? "Done"
                        : nextStatus.Equals("Open", StringComparison.OrdinalIgnoreCase)
                            ? "Pending"
                            : "InProgress";
                    st.CompletedAt = st.Status == "Done" ? DateTime.UtcNow : null;
                    st.UpdatedAt = DateTime.UtcNow;
                }
            }

            if (nextStatus.Equals("Resolved", StringComparison.OrdinalIgnoreCase))
            {
                order.ResolvedAt = DateTime.UtcNow;

                // If linked to room, check if any other open critical/high work order exists
                if (order.RoomId.HasValue && order.Room != null)
                {
                    var hasOtherCritical = await _context.MaintenanceWorkOrders
                        .AnyAsync(w => w.Id != order.Id && w.RoomId == order.RoomId.Value && w.Status != "Resolved" && (w.Severity == "Critical" || w.Severity == "High"), cancellationToken);

                    if (!hasOtherCritical)
                    {
                        // Check if room needs cleaning or can be made available
                        order.Room.Status = Statuses.Cleaning; // Send to housekeeping queue for wipe down
                        order.Room.UpdatedAt = DateTime.UtcNow;
                    }
                }
            }

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                action: "UpdateMaintenanceStatus",
                category: "Maintenance",
                entityName: "MaintenanceWorkOrder",
                entityId: order.Id.ToString(),
                details: $"Work order '{order.Title}' status updated to '{nextStatus}'"
            );

            if (order.Room != null)
            {
                await _hubContext.Clients.Group(DashboardHub.GroupName).SendAsync("RoomStatusChanged", new
                {
                    roomId = order.Room.Id,
                    roomNumber = order.Room.RoomNumber,
                    status = order.Room.Status
                }, cancellationToken);
            }

            return Ok(order);
        }

        // =========================================================================
        // 6. ASSIGN TECHNICIAN
        // =========================================================================
        public sealed class AssignTechnicianDto
        {
            public string TechnicianName { get; set; } = string.Empty;
            public string? UserId { get; set; }
        }

        [HttpPatch("work-orders/{id:guid}/assign")]
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelServiceManager},{Roles.Staff}")]
        public async Task<IActionResult> AssignTechnician(
            Guid id,
            [FromBody] AssignTechnicianDto dto,
            CancellationToken cancellationToken)
        {
            var (allowed, caller) = await EnsureMaintenanceAccessAsync(cancellationToken);
            if (!allowed || caller is null) return Forbid();

            var order = await _context.MaintenanceWorkOrders.FirstOrDefaultAsync(w => w.Id == id, cancellationToken);
            if (order is null)
            {
                return NotFound(new { message = "Work order not found." });
            }

            ApplicationUser? assignee = null;
            if (!string.IsNullOrWhiteSpace(dto.UserId))
            {
                assignee = await _userManager.FindByIdAsync(dto.UserId.Trim());
            }

            order.AssignedTechnician = assignee?.FullName ?? (string.IsNullOrWhiteSpace(dto.TechnicianName) ? "Maintenance Staff" : dto.TechnicianName.Trim());
            order.AssignedUserId = assignee?.Id;
            order.AssignedByUserId = caller.UserId;

            if (assignee != null)
            {
                StaffTask? staffTask = order.StaffTaskId.HasValue
                    ? await _context.StaffTasks.FirstOrDefaultAsync(st => st.Id == order.StaffTaskId.Value, cancellationToken)
                    : null;

                if (staffTask is null)
                {
                    staffTask = new StaffTask
                    {
                        Title = $"Maintenance: {order.Title} ({order.Location})",
                        Description = order.Description ?? $"Assigned work order ({order.Severity} severity).",
                        Category = "Maintenance",
                        Priority = order.Severity == "Critical" ? "Urgent" : order.Severity,
                        Status = order.Status == "Resolved" ? "Done" : "Pending",
                        DepartmentId = assignee.DepartmentId ?? caller.DepartmentId,
                        AssignedToUserId = assignee.Id,
                        AssignedByUserId = caller.UserId,
                        LinkedEntityType = "MaintenanceWorkOrder",
                        LinkedEntityId = order.Id.ToString(),
                        CreatedAt = DateTime.UtcNow,
                        UpdatedAt = DateTime.UtcNow
                    };
                    _context.StaffTasks.Add(staffTask);
                    order.StaffTaskId = staffTask.Id;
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
                        Title: $"Maintenance Assigned: {order.Title}",
                        Message: $"Location: {order.Location} ({order.Severity}). Assigned by {caller.FullName}.",
                        Type: "task",
                        Link: "/pms/tasks/assigned"
                    ),
                    NotificationCategory.General,
                    saveToDatabase: true,
                    cancellationToken: cancellationToken);
            }

            return Ok(order);
        }

        // =========================================================================
        // 7. RESOLVE WORK ORDER & UNLOCK ROOM
        // =========================================================================
        public sealed class ResolveWorkOrderDto
        {
            public string? ResolutionNotes { get; set; }
            public string? NextRoomStatus { get; set; } // Available, Cleaning, Maintenance
        }

        [HttpPost("work-orders/{id:guid}/resolve")]
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelServiceManager},{Roles.Staff}")]
        public async Task<IActionResult> ResolveWorkOrder(
            Guid id,
            [FromBody] ResolveWorkOrderDto dto,
            CancellationToken cancellationToken)
        {
            var (allowed, _) = await EnsureMaintenanceAccessAsync(cancellationToken);
            if (!allowed) return Forbid();

            var order = await _context.MaintenanceWorkOrders
                .Include(w => w.Room)
                .FirstOrDefaultAsync(w => w.Id == id, cancellationToken);

            if (order is null)
            {
                return NotFound(new { message = "Work order not found." });
            }

            order.Status = "Resolved";
            order.ResolvedAt = DateTime.UtcNow;

            if (order.StaffTaskId.HasValue)
            {
                var st = await _context.StaffTasks.FirstOrDefaultAsync(x => x.Id == order.StaffTaskId.Value, cancellationToken);
                if (st != null)
                {
                    st.Status = "Done";
                    st.CompletedAt = DateTime.UtcNow;
                    st.UpdatedAt = DateTime.UtcNow;
                }
            }
            if (!string.IsNullOrWhiteSpace(dto.ResolutionNotes))
            {
                var updatedDesc = string.IsNullOrWhiteSpace(order.Description)
                    ? $"[Resolved] {dto.ResolutionNotes.Trim()}"
                    : $"{order.Description}\n[Resolved] {dto.ResolutionNotes.Trim()}";
                order.Description = updatedDesc.Length > 500 ? updatedDesc[..500] : updatedDesc;
            }

            string[] allowedPostRepair = [Statuses.Cleaning, Statuses.Available, Statuses.Blocked];
            var nextStatus = Statuses.Cleaning;
            if (!string.IsNullOrWhiteSpace(dto.NextRoomStatus))
            {
                var matched = allowedPostRepair.FirstOrDefault(s =>
                    string.Equals(s, dto.NextRoomStatus.Trim(), StringComparison.OrdinalIgnoreCase));
                if (matched is null)
                {
                    return BadRequest(new { message = "NextRoomStatus must be Cleaning, Available, or Blocked." });
                }
                nextStatus = matched;
            }

            var hasOtherOpenCritical = order.RoomId.HasValue && await _context.MaintenanceWorkOrders
                .AnyAsync(w => w.Id != order.Id && w.RoomId == order.RoomId &&
                               w.Status != "Resolved" &&
                               (w.Severity == "Critical" || w.Severity == "High"),
                          cancellationToken);

            if (order.Room != null && order.Room.Status != Statuses.Occupied && !hasOtherOpenCritical)
            {
                order.Room.Status = nextStatus;
                order.Room.UpdatedAt = DateTime.UtcNow;

                // If sent to cleaning, automatically generate a Housekeeping turnover task
                if (nextStatus == Statuses.Cleaning)
                {
                    var existingPendingTask = await _context.HousekeepingTasks
                        .FirstOrDefaultAsync(t => t.RoomId == order.Room.Id && t.Status != "Clean", cancellationToken);

                    if (existingPendingTask == null)
                    {
                        _context.HousekeepingTasks.Add(new HousekeepingTask
                        {
                            RoomId = order.Room.Id,
                            RoomNumber = order.Room.RoomNumber,
                            RoomCategory = order.Room.Category ?? "Standard",
                            Priority = "Normal",
                            Status = "Pending",
                            AssignedAttendant = "Housekeeping Staff",
                            DueTime = BdTimeHelper.FormatFutureBdTime(TimeSpan.FromHours(2)),
                            CreatedAt = DateTime.UtcNow
                        });
                    }
                }
            }

            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                action: "ResolveMaintenanceWorkOrder",
                category: "Maintenance",
                entityName: "MaintenanceWorkOrder",
                entityId: order.Id.ToString(),
                details: $"Work order '{order.Title}' resolved. Room status set to '{nextStatus}'"
            );

            if (order.Room != null)
            {
                await _hubContext.Clients.Group(DashboardHub.GroupName).SendAsync("RoomStatusChanged", new
                {
                    roomId = order.Room.Id,
                    roomNumber = order.Room.RoomNumber,
                    status = order.Room.Status
                }, cancellationToken);
            }

            return Ok(new
            {
                order,
                message = $"Work order marked resolved. Room set to '{nextStatus}'."
            });
        }

        // =========================================================================
        // 8. LIST ACTIVE MAINTENANCE TECHNICIANS
        // =========================================================================
        [HttpGet("staff")]
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelServiceManager},{Roles.Staff}")]
        public async Task<IActionResult> GetMaintenanceStaff(CancellationToken cancellationToken)
        {
            var (allowed, _) = await EnsureMaintenanceAccessAsync(cancellationToken);
            if (!allowed) return Forbid();

            var staff = await _context.StaffMembers
                .AsNoTracking()
                .Include(s => s.Department)
                .Where(s => s.Department != null &&
                            (s.Department.ScopeKey == DepartmentScopes.Maintenance ||
                             s.Department.Name.Contains("Maintenance") ||
                             s.Department.Name.Contains("Engineering") ||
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
        // 9. DELETE WORK ORDER
        // =========================================================================
        [HttpDelete("work-orders/{id:guid}")]
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelServiceManager}")]
        public async Task<IActionResult> DeleteWorkOrder(Guid id, CancellationToken cancellationToken)
        {
            var order = await _context.MaintenanceWorkOrders.FirstOrDefaultAsync(w => w.Id == id, cancellationToken);
            if (order is null)
            {
                return NotFound(new { message = "Work order not found." });
            }

            _context.MaintenanceWorkOrders.Remove(order);
            await _context.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                action: "DeleteMaintenanceWorkOrder",
                category: "Maintenance",
                entityName: "MaintenanceWorkOrder",
                entityId: id.ToString(),
                details: $"Deleted maintenance work order '{order.Title}' ({order.Location})");

            return Ok(new { message = "Work order deleted." });
        }
    }
}
