using Hotel_Management_System_Backend_dotNet.Common.Constants;
using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.DTOs.Role;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Controllers
{
    [Route("api/roles")]
    [ApiController]
    [Authorize(Policy = "AdminOnly")]
    public class RolesController(
        RoleManager<IdentityRole> roleManager,
        UserManager<ApplicationUser> userManager,
        ApplicationDbContext dbContext,
        IAuditService auditService) : ControllerBase
    {
        private readonly RoleManager<IdentityRole> _roleManager = roleManager;
        private readonly UserManager<ApplicationUser> _userManager = userManager;
        private readonly ApplicationDbContext _dbContext = dbContext;
        private readonly IAuditService _auditService = auditService;

        private static readonly HashSet<string> SystemRoles = new(StringComparer.OrdinalIgnoreCase)
        {
            "SuperAdmin",
            "Admin",
            "Staff",
            "Guest"
        };

        // GET: api/roles
        [HttpGet]
        public async Task<IActionResult> GetRoles()
        {
            var identityRoles = await _roleManager.Roles.OrderBy(r => r.Name).ToListAsync();
            var allRolePermissions = await _dbContext.RolePermissions.ToListAsync();

            var result = new List<RoleDto>();

            foreach (var role in identityRoles)
            {
                var roleName = role.Name ?? string.Empty;
                var usersInRole = await _userManager.GetUsersInRoleAsync(roleName);
                var permissions = allRolePermissions
                    .Where(rp => rp.RoleName.Equals(roleName, StringComparison.OrdinalIgnoreCase))
                    .Select(rp => rp.PermissionKey)
                    .Distinct()
                    .ToList();

                result.Add(new RoleDto
                {
                    Id = role.Id,
                    Name = roleName,
                    Description = GetDefaultRoleDescription(roleName),
                    IsSystem = SystemRoles.Contains(roleName),
                    UsersCount = usersInRole.Count,
                    PermissionsCount = permissions.Count,
                    Permissions = permissions
                });
            }

            return Ok(result);
        }

        // POST: api/roles
        [HttpPost]
        public async Task<IActionResult> CreateRole([FromBody] CreateRoleRequestDto dto)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            var roleName = dto.Name.Trim();
            if (await _roleManager.RoleExistsAsync(roleName))
            {
                return Conflict(new { message = $"Role '{roleName}' already exists." });
            }

            var role = new IdentityRole(roleName);
            var result = await _roleManager.CreateAsync(role);
            if (!result.Succeeded)
            {
                return BadRequest(new { message = "Failed to create role.", errors = result.Errors.Select(e => e.Description) });
            }

            // Assign initial permissions if provided
            if (dto.Permissions != null && dto.Permissions.Count > 0)
            {
                foreach (var perm in dto.Permissions.Distinct())
                {
                    _dbContext.RolePermissions.Add(new RolePermission
                    {
                        RoleId = role.Id,
                        RoleName = roleName,
                        PermissionKey = perm.Trim(),
                        CreatedAt = DateTime.UtcNow
                    });
                }
                await _dbContext.SaveChangesAsync();
            }

            await _auditService.LogAsync(
                action: "CreateRole",
                category: "Permissions",
                entityName: "IdentityRole",
                entityId: role.Id,
                details: $"Created role '{roleName}' with {dto.Permissions?.Count ?? 0} permission(s)",
                newValues: new { Name = roleName, Permissions = dto.Permissions }
            );

            return Ok(new { message = "Role created successfully.", id = role.Id, name = roleName });
        }

        // PUT: api/roles/{id}
        [HttpPut("{id}")]
        public async Task<IActionResult> UpdateRole(string id, [FromBody] UpdateRoleRequestDto dto)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            var role = await _roleManager.FindByIdAsync(id);
            if (role == null)
            {
                return NotFound(new { message = $"Role with ID '{id}' was not found." });
            }

            var oldName = role.Name ?? string.Empty;
            if (SystemRoles.Contains(oldName))
            {
                return BadRequest(new { message = $"System role '{oldName}' cannot be renamed." });
            }

            var newName = dto.Name.Trim();
            if (!string.Equals(oldName, newName, StringComparison.OrdinalIgnoreCase))
            {
                if (await _roleManager.RoleExistsAsync(newName))
                {
                    return Conflict(new { message = $"Role name '{newName}' already exists." });
                }

                role.Name = newName;
                var result = await _roleManager.UpdateAsync(role);
                if (!result.Succeeded)
                {
                    return BadRequest(new { message = "Failed to update role.", errors = result.Errors.Select(e => e.Description) });
                }

                // Update RolePermissions table
                var perms = await _dbContext.RolePermissions.Where(rp => rp.RoleName == oldName).ToListAsync();
                foreach (var p in perms)
                {
                    p.RoleName = newName;
                }
                await _dbContext.SaveChangesAsync();

                await _auditService.LogAsync(
                    action: "UpdateRole",
                    category: "Permissions",
                    entityName: "IdentityRole",
                    entityId: id,
                    details: $"Renamed role from '{oldName}' to '{newName}'",
                    oldValues: new { Name = oldName },
                    newValues: new { Name = newName }
                );
            }

            return Ok(new { message = "Role updated successfully." });
        }

        // DELETE: api/roles/{id}
        [HttpDelete("{id}")]
        public async Task<IActionResult> DeleteRole(string id)
        {
            var role = await _roleManager.FindByIdAsync(id);
            if (role == null)
            {
                return NotFound(new { message = $"Role with ID '{id}' was not found." });
            }

            var roleName = role.Name ?? string.Empty;
            if (SystemRoles.Contains(roleName))
            {
                return BadRequest(new { message = $"System role '{roleName}' cannot be deleted." });
            }

            var usersInRole = await _userManager.GetUsersInRoleAsync(roleName);
            if (usersInRole.Count > 0)
            {
                return BadRequest(new { message = $"Cannot delete role '{roleName}' because {usersInRole.Count} user(s) are assigned to it. Reassign these users first." });
            }

            // Remove associated permissions
            var perms = await _dbContext.RolePermissions.Where(rp => rp.RoleName == roleName).ToListAsync();
            _dbContext.RolePermissions.RemoveRange(perms);
            await _dbContext.SaveChangesAsync();

            var result = await _roleManager.DeleteAsync(role);
            if (!result.Succeeded)
            {
                return BadRequest(new { message = "Failed to delete role.", errors = result.Errors.Select(e => e.Description) });
            }

            await _auditService.LogAsync(
                action: "DeleteRole",
                category: "Permissions",
                entityName: "IdentityRole",
                entityId: id,
                details: $"Deleted role '{roleName}'",
                oldValues: new { Name = roleName }
            );

            return Ok(new { message = $"Role '{roleName}' deleted successfully." });
        }

        // GET: api/roles/{roleName}/permissions
        [HttpGet("{roleName}/permissions")]
        public async Task<IActionResult> GetRolePermissions(string roleName)
        {
            var permissions = await _dbContext.RolePermissions
                .Where(rp => rp.RoleName.ToLower() == roleName.ToLower())
                .Select(rp => rp.PermissionKey)
                .Distinct()
                .ToListAsync();

            return Ok(permissions);
        }

        // PUT: api/roles/{roleName}/permissions
        [HttpPut("{roleName}/permissions")]
        public async Task<IActionResult> UpdateRolePermissions(string roleName, [FromBody] UpdateRolePermissionsRequestDto dto)
        {
            var role = await _roleManager.FindByNameAsync(roleName);
            var roleId = role?.Id ?? roleName;

            // Remove existing permissions for this role
            var existing = await _dbContext.RolePermissions
                .Where(rp => rp.RoleName.ToLower() == roleName.ToLower())
                .ToListAsync();

            _dbContext.RolePermissions.RemoveRange(existing);

            // Add new permissions
            if (dto.Permissions != null && dto.Permissions.Count > 0)
            {
                foreach (var perm in dto.Permissions.Distinct())
                {
                    _dbContext.RolePermissions.Add(new RolePermission
                    {
                        RoleId = roleId,
                        RoleName = roleName,
                        PermissionKey = perm.Trim(),
                        CreatedAt = DateTime.UtcNow
                    });
                }
            }

            await _dbContext.SaveChangesAsync();

            await _auditService.LogAsync(
                action: "UpdateRolePermissions",
                category: "Permissions",
                entityName: "RolePermission",
                entityId: roleId,
                details: $"Updated permissions for role '{roleName}' ({dto.Permissions?.Count ?? 0} active permissions)",
                oldValues: new { Count = existing.Count },
                newValues: new { Permissions = dto.Permissions }
            );

            return Ok(new { message = $"Permissions updated for role '{roleName}'.", count = dto.Permissions?.Count ?? 0 });
        }

        // GET: api/roles/permissions-catalog
        [HttpGet("permissions-catalog")]
        public IActionResult GetPermissionsCatalog()
        {
            var catalog = GetAllSystemPermissions();
            return Ok(catalog);
        }

        private static string GetDefaultRoleDescription(string roleName)
        {
            return roleName switch
            {
                "SuperAdmin" => "Full system administrative access including core configuration, user deletion, and security controls.",
                "Admin" => "Hotel operations administrator with permissions across reservations, front desk, housekeeping, finance, and staff management.",
                "Staff" => "Hotel floor and desk staff access for managing daily guest check-ins, reservations, and room statuses.",
                "Guest" => "Standard customer account with permissions to browse catalog, view past bookings, and leave reviews.",
                "FrontDeskManager" => "Front office leadership responsible for room assignments, cashier settlements, and guest transfers.",
                "HousekeepingLead" => "Supervises room cleanliness inspection, task assignment, and linen/supplies replenishment.",
                "MaintenanceStaff" => "Manages room work orders, facility repairs, and equipment servicing.",
                "Accountant" => "Oversees hotel ledger, folios, cashier reconciliation, and revenue auditing.",
                _ => $"Custom role with tailored permissions for {roleName}."
            };
        }

        private static List<PermissionCategoryDto> GetAllSystemPermissions()
        {
            return new List<PermissionCategoryDto>
            {
                new()
                {
                    Category = "overview",
                    CategoryLabel = "Dashboard & Overview",
                    Permissions = new List<PermissionItemDto>
                    {
                        new() { Key = "dashboard.view", Label = "View PMS Dashboard", Category = "overview", Description = "Access main operations dashboard and real-time KPI metrics." },
                        new() { Key = "calendar.view", Label = "View Operations Calendar", Category = "overview", Description = "Inspect room tape chart, reservations, and arrivals timeline." },
                        new() { Key = "notifications.view", Label = "View Notifications & Alerts", Category = "overview", Description = "Receive system alerts, inquiry pings, and task notifications." }
                    }
                },
                new()
                {
                    Category = "reservations",
                    CategoryLabel = "Front Office - Reservations",
                    Permissions = new List<PermissionItemDto>
                    {
                        new() { Key = "reservations.view", Label = "View Reservations", Category = "reservations", Description = "List and search all booking records." },
                        new() { Key = "reservations.create", Label = "Create Reservations", Category = "reservations", Description = "Book walk-in, phone, or corporate reservations." },
                        new() { Key = "reservations.update", Label = "Edit Reservations", Category = "reservations", Description = "Modify guest dates, rate plans, and room notes." },
                        new() { Key = "reservations.cancel", Label = "Cancel Reservations", Category = "reservations", Description = "Process cancellations and apply cancellation policies." },
                        new() { Key = "reservations.checkin", Label = "Perform Check-in", Category = "reservations", Description = "Check in arriving guests and issue digital keys." },
                        new() { Key = "reservations.checkout", Label = "Perform Check-out", Category = "reservations", Description = "Check out departing guests and finalize folios." }
                    }
                },
                new()
                {
                    Category = "frontdesk",
                    CategoryLabel = "Front Office - Front Desk",
                    Permissions = new List<PermissionItemDto>
                    {
                        new() { Key = "frontdesk.view", Label = "Access Front Desk Console", Category = "frontdesk", Description = "Access front desk command center and queues." },
                        new() { Key = "frontdesk.arrivals", Label = "Manage Arrivals Queue", Category = "frontdesk", Description = "Process expected arrivals and overdue check-ins." },
                        new() { Key = "frontdesk.departures", Label = "Manage Departures Queue", Category = "frontdesk", Description = "Process scheduled departures and folio settlements." },
                        new() { Key = "frontdesk.cashier", Label = "Front Desk Cashier", Category = "frontdesk", Description = "Operate front desk drawer and collect guest payments." }
                    }
                },
                new()
                {
                    Category = "guests",
                    CategoryLabel = "Front Office - Guests CRM",
                    Permissions = new List<PermissionItemDto>
                    {
                        new() { Key = "guests.view", Label = "View Guest Profiles", Category = "guests", Description = "Search guest history and stay preferences." },
                        new() { Key = "guests.create", Label = "Create Guest Profiles", Category = "guests", Description = "Register new guest files with contact details." },
                        new() { Key = "guests.update", Label = "Update Guest Profiles", Category = "guests", Description = "Edit VIP tiers, notes, and preferences." },
                        new() { Key = "guests.feedback", Label = "Manage Guest Reviews & Feedback", Category = "guests", Description = "Respond to reviews and resolve guest complaints." }
                    }
                },
                new()
                {
                    Category = "rooms",
                    CategoryLabel = "Front Office - Rooms & Inventory",
                    Permissions = new List<PermissionItemDto>
                    {
                        new() { Key = "rooms.view", Label = "View Room Inventory", Category = "rooms", Description = "Inspect all hotel rooms, types, and amenities." },
                        new() { Key = "rooms.create", Label = "Create Rooms", Category = "rooms", Description = "Add new rooms, room categories, or amenities." },
                        new() { Key = "rooms.update", Label = "Update Room Details", Category = "rooms", Description = "Edit prices, images, and description." },
                        new() { Key = "rooms.delete", Label = "Delete Rooms", Category = "rooms", Description = "Remove room records from database." },
                        new() { Key = "rooms.assign", Label = "Assign & Transfer Rooms", Category = "rooms", Description = "Assign room numbers and execute room swaps." }
                    }
                },
                new()
                {
                    Category = "billing",
                    CategoryLabel = "Front Office - Billing & Audit",
                    Permissions = new List<PermissionItemDto>
                    {
                        new() { Key = "billing.view", Label = "View Invoices & Folios", Category = "billing", Description = "Examine guest folios and charges." },
                        new() { Key = "billing.folio", Label = "Manage Folio Charges", Category = "billing", Description = "Post extra charges, room service, or mini-bar." },
                        new() { Key = "billing.payment", Label = "Accept Payments", Category = "billing", Description = "Process credit card, cash, or wire payments." },
                        new() { Key = "billing.refund", Label = "Issue Refunds", Category = "billing", Description = "Authorize billing charge refunds." },
                        new() { Key = "nightaudit.view", Label = "View Night Audit", Category = "billing", Description = "Inspect end-of-day balances." },
                        new() { Key = "nightaudit.run", Label = "Execute Night Audit", Category = "billing", Description = "Close daily hotel financial ledger." }
                    }
                },
                new()
                {
                    Category = "operations",
                    CategoryLabel = "Hotel Operations",
                    Permissions = new List<PermissionItemDto>
                    {
                        new() { Key = "housekeeping.view", Label = "View Housekeeping Status", Category = "operations", Description = "Inspect room cleaning status board." },
                        new() { Key = "housekeeping.task.create", Label = "Create Cleaning Tasks", Category = "operations", Description = "Schedule deep cleans and room turns." },
                        new() { Key = "housekeeping.task.assign", Label = "Assign Cleaning Tasks", Category = "operations", Description = "Dispatch room attendants to floors." },
                        new() { Key = "housekeeping.task.complete", Label = "Complete Cleaning Tasks", Category = "operations", Description = "Mark room clean and inspected for guests." },
                        new() { Key = "maintenance.view", Label = "View Maintenance Orders", Category = "operations", Description = "Inspect equipment and repair requests." },
                        new() { Key = "maintenance.request.create", Label = "Create Maintenance Request", Category = "operations", Description = "Report broken fixtures or equipment." },
                        new() { Key = "maintenance.workorder.manage", Label = "Manage Work Orders", Category = "operations", Description = "Close work orders and assign technicians." },
                        new() { Key = "roomservice.view", Label = "View F&B / Room Service", Category = "operations", Description = "Inspect dining orders from rooms." },
                        new() { Key = "roomservice.order.create", Label = "Create Room Service Order", Category = "operations", Description = "Place guest kitchen orders." },
                        new() { Key = "roomservice.order.update", Label = "Update Room Service Order", Category = "operations", Description = "Update kitchen preparation status." },
                        new() { Key = "inventory.view", Label = "View Inventory", Category = "operations", Description = "Inspect stock levels for linens and amenities." },
                        new() { Key = "inventory.stock.manage", Label = "Manage Inventory Stock", Category = "operations", Description = "Receive shipments and update counts." },
                        new() { Key = "facilities.view", Label = "View Hotel Facilities", Category = "operations", Description = "Inspect pool, spa, gym, and conference rooms." }
                    }
                },
                new()
                {
                    Category = "finance",
                    CategoryLabel = "Business & Finance",
                    Permissions = new List<PermissionItemDto>
                    {
                        new() { Key = "finance.view", Label = "View Financial Records", Category = "finance", Description = "Access hotel accounts and cash flow reports." },
                        new() { Key = "finance.transaction.create", Label = "Create Transaction", Category = "finance", Description = "Post income or operational expenses." },
                        new() { Key = "finance.transaction.approve", Label = "Approve Financials", Category = "finance", Description = "Authorize departmental purchase vouchers." },
                        new() { Key = "finance.expense.manage", Label = "Manage Expenses", Category = "finance", Description = "Record departmental expense receipts." },
                        new() { Key = "finance.report.view", Label = "View Financial Statements", Category = "finance", Description = "Generate P&L, RevPAR, and ADR reports." },
                        new() { Key = "revenue.view", Label = "View Revenue Management", Category = "finance", Description = "Inspect occupancy yields and dynamic pricing." },
                        new() { Key = "revenue.analytics", Label = "Revenue Analytics", Category = "finance", Description = "Manage dynamic pricing strategies." },
                        new() { Key = "reports.view", Label = "View Reports & Analytics", Category = "finance", Description = "View standard operational reports." },
                        new() { Key = "reports.custom", Label = "Generate Custom Reports", Category = "finance", Description = "Export tailored reporting spreadsheets." }
                    }
                },
                new()
                {
                    Category = "people",
                    CategoryLabel = "People Management",
                    Permissions = new List<PermissionItemDto>
                    {
                        new() { Key = "staff.view", Label = "View Staff & Departments", Category = "people", Description = "Access employee directory and department profiles." },
                        new() { Key = "staff.manage", Label = "Manage Staff & Departments", Category = "people", Description = "Hire, edit, assign shifts, and manage departments." }
                    }
                },
                new()
                {
                    Category = "administration",
                    CategoryLabel = "System Administration",
                    Permissions = new List<PermissionItemDto>
                    {
                        new() { Key = "users.view", Label = "View System Users", Category = "administration", Description = "Inspect user accounts and assigned roles." },
                        new() { Key = "users.create", Label = "Create Users", Category = "administration", Description = "Provision new staff and admin logins." },
                        new() { Key = "users.update", Label = "Update Users", Category = "administration", Description = "Change user credentials and profile information." },
                        new() { Key = "users.delete", Label = "Delete Users", Category = "administration", Description = "Revoke and remove user accounts." },
                        new() { Key = "roles.view", Label = "View Roles & Permissions", Category = "administration", Description = "Inspect role matrix and assigned privileges." },
                        new() { Key = "roles.create", Label = "Create Custom Roles", Category = "administration", Description = "Add new system security roles." },
                        new() { Key = "roles.update", Label = "Update Role Permissions", Category = "administration", Description = "Edit role descriptions and toggle permission flags." },
                        new() { Key = "permissions.assign", Label = "Assign Permissions Matrix", Category = "administration", Description = "Modify granular role-permission mappings." },
                        new() { Key = "settings.view", Label = "View System Configuration", Category = "administration", Description = "Inspect hero, gallery, and hotel settings." },
                        new() { Key = "settings.update", Label = "Update System Configuration", Category = "administration", Description = "Update hotel branding, contact info, and policies." },
                        new() { Key = "auditlogs.view", Label = "View Security Audit Logs", Category = "administration", Description = "Inspect staff login history and activity logs." }
                    }
                }
            };
        }
    }
}
