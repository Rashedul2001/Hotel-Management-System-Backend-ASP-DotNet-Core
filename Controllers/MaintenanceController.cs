using System.ComponentModel.DataAnnotations;
using Hotel_Management_System_Backend_dotNet.Common.Constants;
using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Entities.Authorization;
using Hotel_Management_System_Backend_dotNet.Hubs;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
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
        IHubContext<DashboardHub> hubContext) : ControllerBase
    {
        private readonly ApplicationDbContext _context = context;
        private readonly IAuditService _auditService = auditService;
        private readonly IHubContext<DashboardHub> _hubContext = hubContext;

        // =========================================================================
        // 1. DASHBOARD OVERVIEW & KPIS
        // =========================================================================
        [HttpGet("dashboard")]
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelService},{Roles.FrontDesk},{Roles.Staff}")]
        public async Task<IActionResult> GetDashboard(CancellationToken cancellationToken)
        {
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
                .Where(s => s.Department != null && s.Department.Name.Contains("Maintenance") && s.Status == "Active")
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
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelService},{Roles.FrontDesk},{Roles.Staff}")]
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

            public string? Description { get; set; }
        }

        [HttpPost("work-orders")]
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelService},{Roles.FrontDesk},{Roles.Staff}")]
        public async Task<IActionResult> CreateWorkOrder(
            [FromBody] CreateMaintenanceWorkOrderDto dto,
            CancellationToken cancellationToken)
        {
            var severity = !string.IsNullOrWhiteSpace(dto.Severity) ? dto.Severity.Trim() : "Medium";
            var technician = !string.IsNullOrWhiteSpace(dto.AssignedTechnician) ? dto.AssignedTechnician.Trim() : "Maintenance Staff";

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
                Description = dto.Description?.Trim(),
                ReportedAt = DateTime.UtcNow
            };

            _context.MaintenanceWorkOrders.Add(workOrder);

            // Notify staff of new work order
            _context.Notifications.Add(new Notification
            {
                Title = $"New Maintenance Order: {dto.Title}",
                Message = $"Severity: {severity} at {dto.Location}. Assigned to {technician}.",
                Type = "maintenance",
                Link = "/pms/maintenance/work-orders",
                TargetRole = Roles.HotelService,
                CreatedAt = DateTime.UtcNow
            });

            await _context.SaveChangesAsync(cancellationToken);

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
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelService},{Roles.FrontDesk},{Roles.Staff}")]
        public async Task<IActionResult> GetWorkOrderById(Guid id, CancellationToken cancellationToken)
        {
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
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelService},{Roles.FrontDesk},{Roles.Staff}")]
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

            var nextStatus = dto.Status.Trim();
            order.Status = nextStatus;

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
            [Required]
            public string TechnicianName { get; set; } = string.Empty;
        }

        [HttpPatch("work-orders/{id:guid}/assign")]
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelService},{Roles.FrontDesk},{Roles.Staff}")]
        public async Task<IActionResult> AssignTechnician(
            Guid id,
            [FromBody] AssignTechnicianDto dto,
            CancellationToken cancellationToken)
        {
            var order = await _context.MaintenanceWorkOrders.FirstOrDefaultAsync(w => w.Id == id, cancellationToken);
            if (order is null)
            {
                return NotFound(new { message = "Work order not found." });
            }

            order.AssignedTechnician = dto.TechnicianName.Trim();
            await _context.SaveChangesAsync(cancellationToken);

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
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelService},{Roles.FrontDesk},{Roles.Staff}")]
        public async Task<IActionResult> ResolveWorkOrder(
            Guid id,
            [FromBody] ResolveWorkOrderDto dto,
            CancellationToken cancellationToken)
        {
            var order = await _context.MaintenanceWorkOrders
                .Include(w => w.Room)
                .FirstOrDefaultAsync(w => w.Id == id, cancellationToken);

            if (order is null)
            {
                return NotFound(new { message = "Work order not found." });
            }

            order.Status = "Resolved";
            order.ResolvedAt = DateTime.UtcNow;
            if (!string.IsNullOrWhiteSpace(dto.ResolutionNotes))
            {
                order.Description = string.IsNullOrWhiteSpace(order.Description)
                    ? $"[Resolved] {dto.ResolutionNotes.Trim()}"
                    : $"{order.Description}\n[Resolved] {dto.ResolutionNotes.Trim()}";
            }

            var nextStatus = !string.IsNullOrWhiteSpace(dto.NextRoomStatus)
                ? dto.NextRoomStatus.Trim()
                : Statuses.Cleaning; // standard practice: room is cleaned after repair

            if (order.Room != null)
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
                            DueTime = DateTime.UtcNow.AddHours(2).ToString("HH:mm"),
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
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelService},{Roles.FrontDesk},{Roles.Staff}")]
        public async Task<IActionResult> GetMaintenanceStaff(CancellationToken cancellationToken)
        {
            var staff = await _context.StaffMembers
                .AsNoTracking()
                .Include(s => s.Department)
                .Where(s => s.Department != null && s.Department.Name.Contains("Maintenance") && s.Status == "Active")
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
        // 9. DELETE WORK ORDER
        // =========================================================================
        [HttpDelete("work-orders/{id:guid}")]
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin}")]
        public async Task<IActionResult> DeleteWorkOrder(Guid id, CancellationToken cancellationToken)
        {
            var order = await _context.MaintenanceWorkOrders.FirstOrDefaultAsync(w => w.Id == id, cancellationToken);
            if (order is null)
            {
                return NotFound(new { message = "Work order not found." });
            }

            _context.MaintenanceWorkOrders.Remove(order);
            await _context.SaveChangesAsync(cancellationToken);

            return Ok(new { message = "Work order deleted." });
        }
    }
}
