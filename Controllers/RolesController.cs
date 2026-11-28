using Hotel_Management_System_Backend_dotNet.DTOs.Role;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Entities.Authorization;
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
        IAuditService auditService) : ControllerBase
    {
        private readonly RoleManager<IdentityRole> _roleManager = roleManager;
        private readonly UserManager<ApplicationUser> _userManager = userManager;
        private readonly IAuditService _auditService = auditService;

        private static readonly HashSet<string> SystemRoles = new(Roles.SystemRoles, StringComparer.OrdinalIgnoreCase);

        // GET: api/roles
        [HttpGet]
        public async Task<IActionResult> GetRoles()
        {
            var identityRoles = await _roleManager.Roles.OrderBy(r => r.Name).ToListAsync();
            var result = new List<RoleDto>();

            foreach (var role in identityRoles)
            {
                var roleName = role.Name ?? string.Empty;
                var usersInRole = await _userManager.GetUsersInRoleAsync(roleName);

                result.Add(new RoleDto
                {
                    Id = role.Id,
                    Name = roleName,
                    Description = GetDefaultRoleDescription(roleName),
                    IsSystem = SystemRoles.Contains(roleName),
                    UsersCount = usersInRole.Count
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

            await _auditService.LogAsync(
                action: "CreateRole",
                category: "Roles",
                entityName: "IdentityRole",
                entityId: role.Id,
                details: $"Created role '{roleName}'",
                newValues: new { Name = roleName, Description = dto.Description }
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

                await _auditService.LogAsync(
                    action: "UpdateRole",
                    category: "Roles",
                    entityName: "IdentityRole",
                    entityId: id,
                    details: $"Renamed role from '{oldName}' to '{newName}'",
                    oldValues: new { Name = oldName },
                    newValues: new { Name = newName, Description = dto.Description }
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

            var result = await _roleManager.DeleteAsync(role);
            if (!result.Succeeded)
            {
                return BadRequest(new { message = "Failed to delete role.", errors = result.Errors.Select(e => e.Description) });
            }

            await _auditService.LogAsync(
                action: "DeleteRole",
                category: "Roles",
                entityName: "IdentityRole",
                entityId: id,
                details: $"Deleted role '{roleName}'",
                oldValues: new { Name = roleName }
            );

            return Ok(new { message = $"Role '{roleName}' deleted successfully." });
        }

        private static string GetDefaultRoleDescription(string roleName)
        {
            return roleName switch
            {
                Roles.SuperAdmin => "Full unrestricted system access across all PMS modules, security settings, and administrators.",
                Roles.Admin => "Hotel administrator with authority across operations, HR, finance, and role assignments (excluding SuperAdmin).",
                Roles.FrontDeskManager => "Front Desk Manager overseeing reservations, arrivals, departures, walk-in bookings, billing, and cashier operations.",
                Roles.HotelServiceManager => "Hotel Service Manager overseeing housekeeping, lost & found, maintenance, department inventory, and task assignments.",
                Roles.RestaurantManager => "Restaurant Manager overseeing dining menus, room service orders, kitchen inventory, and department staff tasks.",
                Roles.FinanceManager => "Finance Manager overseeing income & expense ledgers, department fund request approvals, revenue reports, and staff salary payroll.",
                Roles.Staff => "Operational hotel staff member scoped to their assigned department and assigned task queue.",
                Roles.Guest => "Public hotel guest portal for reservations, in-room dining, folios, reviews, and profile management.",
                _ => $"Role for {roleName}."
            };
        }
    }
}
