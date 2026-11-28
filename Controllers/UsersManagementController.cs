using Hotel_Management_System_Backend_dotNet.Common.Constants;
using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.DTOs.UserManagement;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Entities.Authorization;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace Hotel_Management_System_Backend_dotNet.Controllers
{
    [Route("api/users-management")]
    [ApiController]
    [Authorize(Policy = "AdminOnly")]
    public class UsersManagementController(
        UserManager<ApplicationUser> userManager,
        RoleManager<IdentityRole> roleManager,
        ApplicationDbContext dbContext,
        IAuditService auditService,
        IEmailService emailService,
        INotificationDispatcher notificationDispatcher,
        IPmsAccessService pmsAccess,
        IConfiguration configuration,
        ILogger<UsersManagementController> logger) : ControllerBase
    {
        private readonly UserManager<ApplicationUser> _userManager = userManager;
        private readonly RoleManager<IdentityRole> _roleManager = roleManager;
        private readonly ApplicationDbContext _dbContext = dbContext;
        private readonly IAuditService _auditService = auditService;
        private readonly IEmailService _emailService = emailService;
        private readonly INotificationDispatcher _notificationDispatcher = notificationDispatcher;
        private readonly IPmsAccessService _pmsAccess = pmsAccess;
        private readonly IConfiguration _configuration = configuration;
        private readonly ILogger<UsersManagementController> _logger = logger;

        private string GetFrontendBaseUrl() => (_configuration["Frontend:BaseUrl"] ?? "http://localhost:3000").TrimEnd('/');

        private async Task<(PmsCallerContext? caller, ApplicationUser? target, IList<string> targetRoles, IActionResult? errorResult)>
            AuthorizeTargetMutationAsync(string targetId, IEnumerable<string>? requestedRoles = null)
        {
            var caller = await _pmsAccess.GetCallerContextAsync(User);
            if (caller is null || !caller.IsAdmin)
            {
                return (caller, null, Array.Empty<string>(), Forbid());
            }

            var target = await _userManager.FindByIdAsync(targetId);
            if (target is null)
            {
                return (caller, null, Array.Empty<string>(), NotFound(new { message = $"User with ID '{targetId}' was not found." }));
            }

            var targetRoles = await _userManager.GetRolesAsync(target);
            if (!_pmsAccess.CanModifyTargetRoles(caller, targetRoles, requestedRoles))
            {
                return (caller, target, targetRoles, StatusCode(StatusCodes.Status403Forbidden, new
                {
                    message = "Admin accounts cannot edit, reassign, suspend, or delete SuperAdmin accounts."
                }));
            }

            return (caller, target, targetRoles, null);
        }

        // GET: api/users-management
        [HttpGet]
        public async Task<IActionResult> GetUsers(
            [FromQuery] string? search,
            [FromQuery] string? role,
            [FromQuery] string? departmentId,
            [FromQuery] int page = 1,
            [FromQuery] int limit = 50)
        {
            var query = _dbContext.Users
                .Include(u => u.Department)
                .Include(u => u.Profile)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                query = query.Where(u =>
                    u.FullName.ToLower().Contains(term) ||
                    (u.Email != null && u.Email.ToLower().Contains(term)) ||
                    (u.UserName != null && u.UserName.ToLower().Contains(term))
                );
            }

            if (!string.IsNullOrWhiteSpace(departmentId))
            {
                query = query.Where(u => u.DepartmentId == departmentId);
            }

            var totalCount = await query.CountAsync();

            var users = await query
                .OrderBy(u => u.FullName)
                .Skip((page - 1) * limit)
                .Take(limit)
                .ToListAsync();

            var userIds = users.Select(u => u.Id).ToList();
            var staffMembers = await _dbContext.StaffMembers
                .Include(s => s.Designation)
                .Where(s => s.UserId != null && userIds.Contains(s.UserId))
                .ToListAsync();

            var caller = await _pmsAccess.GetCallerContextAsync(User);
            var result = new List<ManagedUserDto>();

            foreach (var user in users)
            {
                var roles = (await _userManager.GetRolesAsync(user)).ToList();

                if (!string.IsNullOrWhiteSpace(role) && role.ToLower() != "all")
                {
                    if (!roles.Any(r => r.Equals(role, StringComparison.OrdinalIgnoreCase)))
                    {
                        continue;
                    }
                }

                var linkedStaff = staffMembers.FirstOrDefault(s => s.UserId == user.Id);
                var isLockedOut = user.LockoutEnd.HasValue && user.LockoutEnd > DateTimeOffset.UtcNow;
                var isSuperAdminUser = roles.Any(r => r.Equals(Roles.SuperAdmin, StringComparison.OrdinalIgnoreCase));

                result.Add(new ManagedUserDto
                {
                    Id = user.Id,
                    FullName = user.FullName,
                    Email = user.Email ?? string.Empty,
                    UserName = user.UserName ?? string.Empty,
                    PhoneNumber = user.PhoneNumber,
                    ProfilePictureUrl = user.ProfilePictureUrl,
                    Roles = roles,
                    DepartmentId = user.DepartmentId ?? linkedStaff?.DepartmentId,
                    DepartmentName = user.Department?.Name ?? linkedStaff?.Department?.Name,
                    DepartmentCode = user.Department?.Code ?? linkedStaff?.Department?.Code,
                    LinkedStaffId = linkedStaff?.Id,
                    LinkedStaffCode = linkedStaff?.StaffCode,
                    DesignationTitle = linkedStaff?.Designation?.Title,
                    IsProtectedSuperAdmin = isSuperAdminUser && caller?.IsSuperAdmin != true,
                    IsActive = !isLockedOut,
                    PhoneNumberConfirmed = user.PhoneNumberConfirmed,
                    EmailConfirmed = user.EmailConfirmed,
                    TwoFactorEnabled = user.TwoFactorEnabled,
                    LastLoginAt = user.Profile?.LastLoginAt,
                    CreatedAt = user.CreatedAt
                });
            }

            return Ok(new
            {
                total = totalCount,
                page,
                limit,
                items = result
            });
        }

        // GET: api/users-management/{id}
        [HttpGet("{id}")]
        public async Task<IActionResult> GetUserById(string id)
        {
            var caller = await _pmsAccess.GetCallerContextAsync(User);
            var user = await _dbContext.Users
                .Include(u => u.Department)
                .Include(u => u.Profile)
                .FirstOrDefaultAsync(u => u.Id == id);

            if (user == null)
            {
                return NotFound(new { message = $"User with ID '{id}' was not found." });
            }

            var roles = (await _userManager.GetRolesAsync(user)).ToList();
            var linkedStaff = await _dbContext.StaffMembers
                .Include(s => s.Designation)
                .Include(s => s.Department)
                .FirstOrDefaultAsync(s => s.UserId == user.Id);

            var isLockedOut = user.LockoutEnd.HasValue && user.LockoutEnd > DateTimeOffset.UtcNow;
            var isSuperAdminUser = roles.Any(r => r.Equals(Roles.SuperAdmin, StringComparison.OrdinalIgnoreCase));

            return Ok(new ManagedUserDto
            {
                Id = user.Id,
                FullName = user.FullName,
                Email = user.Email ?? string.Empty,
                UserName = user.UserName ?? string.Empty,
                PhoneNumber = user.PhoneNumber,
                ProfilePictureUrl = user.ProfilePictureUrl,
                Roles = roles,
                DepartmentId = user.DepartmentId ?? linkedStaff?.DepartmentId,
                DepartmentName = user.Department?.Name ?? linkedStaff?.Department?.Name,
                DepartmentCode = user.Department?.Code ?? linkedStaff?.Department?.Code,
                LinkedStaffId = linkedStaff?.Id,
                LinkedStaffCode = linkedStaff?.StaffCode,
                DesignationTitle = linkedStaff?.Designation?.Title,
                IsProtectedSuperAdmin = isSuperAdminUser && caller?.IsSuperAdmin != true,
                IsActive = !isLockedOut,
                PhoneNumberConfirmed = user.PhoneNumberConfirmed,
                EmailConfirmed = user.EmailConfirmed,
                TwoFactorEnabled = user.TwoFactorEnabled,
                LastLoginAt = user.Profile?.LastLoginAt,
                CreatedAt = user.CreatedAt
            });
        }

        // POST: api/users-management
        [HttpPost]
        public async Task<IActionResult> CreateUser([FromBody] CreateManagedUserRequestDto dto)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            var caller = await _pmsAccess.GetCallerContextAsync(User);
            var requestedRoles = dto.Roles != null && dto.Roles.Count > 0 ? dto.Roles : new List<string> { Roles.Staff };
            if (caller?.IsSuperAdmin != true &&
                requestedRoles.Any(r => string.Equals(r, Roles.SuperAdmin, StringComparison.OrdinalIgnoreCase)))
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { message = "Only SuperAdmin can assign the SuperAdmin role." });
            }

            var email = dto.Email.Trim().ToLower();
            var existing = await _userManager.FindByEmailAsync(email);
            if (existing != null)
            {
                return Conflict(new { message = $"A user with email '{email}' already exists." });
            }

            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                FullName = dto.FullName.Trim(),
                PhoneNumber = dto.PhoneNumber?.Trim(),
                EmailConfirmed = true,
                DepartmentId = string.IsNullOrWhiteSpace(dto.DepartmentId) ? null : dto.DepartmentId,
                CreatedAt = DateTime.UtcNow
            };

            if (!dto.IsActive)
            {
                user.LockoutEnabled = true;
                user.LockoutEnd = DateTimeOffset.UtcNow.AddYears(100);
            }

            var createResult = await _userManager.CreateAsync(user, dto.Password);
            if (!createResult.Succeeded)
            {
                return BadRequest(new { message = "Failed to create user.", errors = createResult.Errors.Select(e => e.Description) });
            }

            // Assign roles
            var rolesToAssign = requestedRoles;
            foreach (var r in rolesToAssign.Distinct())
            {
                if (await _roleManager.RoleExistsAsync(r))
                {
                    await _userManager.AddToRoleAsync(user, r);
                }
            }

            // Link to staff member if provided
            if (!string.IsNullOrWhiteSpace(dto.LinkedStaffId))
            {
                var staff = await _dbContext.StaffMembers.FindAsync(dto.LinkedStaffId);
                if (staff != null)
                {
                    staff.UserId = user.Id;
                    if (!string.IsNullOrWhiteSpace(user.DepartmentId))
                    {
                        staff.DepartmentId = user.DepartmentId;
                    }
                    staff.UpdatedAt = DateTime.UtcNow;
                    await _dbContext.SaveChangesAsync();
                }
            }

            await _auditService.LogAsync(
                action: "CreateUser",
                category: "Users",
                entityName: "ApplicationUser",
                entityId: user.Id,
                details: $"Created user '{user.FullName}' ({user.Email}) with roles: {string.Join(", ", rolesToAssign)}",
                newValues: new { user.Email, user.FullName, Roles = rolesToAssign, user.DepartmentId }
            );

            return Ok(new { message = "User created successfully.", id = user.Id, email = user.Email });
        }

        // PUT: api/users-management/{id}
        [HttpPut("{id}")]
        public async Task<IActionResult> UpdateUser(string id, [FromBody] UpdateManagedUserRequestDto dto)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            var (_, user, _, authErr) = await AuthorizeTargetMutationAsync(id);
            if (authErr != null || user == null)
            {
                return authErr!;
            }

            var oldValues = new { user.Email, user.FullName, user.PhoneNumber, user.DepartmentId, IsActive = user.LockoutEnd == null };
            var oldEmail = user.Email;
            var emailChanged = false;

            var email = dto.Email.Trim().ToLower();
            if (!string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase))
            {
                var existing = await _userManager.FindByEmailAsync(email);
                if (existing != null && existing.Id != id)
                {
                    return Conflict(new { message = $"Email '{email}' is already in use by another user." });
                }
                user.Email = email;
                user.UserName = email;
                emailChanged = true;
            }

            user.FullName = dto.FullName.Trim();
            user.PhoneNumber = dto.PhoneNumber?.Trim();
            user.DepartmentId = string.IsNullOrWhiteSpace(dto.DepartmentId) ? null : dto.DepartmentId;

            if (dto.IsActive)
            {
                user.LockoutEnd = null;
            }
            else
            {
                user.LockoutEnabled = true;
                user.LockoutEnd = DateTimeOffset.UtcNow.AddYears(100);
            }

            var updateResult = await _userManager.UpdateAsync(user);
            if (!updateResult.Succeeded)
            {
                return BadRequest(new { message = "Failed to update user.", errors = updateResult.Errors.Select(e => e.Description) });
            }

            // Update Staff linkage and keep department/contact fields synchronized
            if (!string.IsNullOrWhiteSpace(dto.LinkedStaffId))
            {
                var oldStaff = await _dbContext.StaffMembers.Where(s => s.UserId == id).ToListAsync();
                foreach (var s in oldStaff)
                {
                    s.UserId = null;
                }

                var targetStaff = await _dbContext.StaffMembers.FindAsync(dto.LinkedStaffId);
                if (targetStaff != null)
                {
                    targetStaff.UserId = id;
                    targetStaff.Email = user.Email ?? targetStaff.Email;
                    targetStaff.DepartmentId = user.DepartmentId ?? targetStaff.DepartmentId;
                    targetStaff.UpdatedAt = DateTime.UtcNow;
                }
                await _dbContext.SaveChangesAsync();
            }
            else
            {
                var linked = await _dbContext.StaffMembers.FirstOrDefaultAsync(s => s.UserId == id);
                if (linked != null)
                {
                    linked.Email = user.Email ?? linked.Email;
                    if (!string.IsNullOrWhiteSpace(user.PhoneNumber)) linked.Phone = user.PhoneNumber;
                    linked.DepartmentId = user.DepartmentId;
                    linked.UpdatedAt = DateTime.UtcNow;
                    await _dbContext.SaveChangesAsync();
                }
            }

            await _auditService.LogAsync(
                action: "UpdateUser",
                category: "Users",
                entityName: "ApplicationUser",
                entityId: id,
                details: $"Updated user profile for '{user.FullName}' ({user.Email})",
                oldValues: oldValues,
                newValues: new { user.Email, user.FullName, user.PhoneNumber, user.DepartmentId, dto.IsActive }
            );

            if (emailChanged)
            {
                var alertPayload = new SecurityAlertEmailPayload(
                    RecipientName: user.FullName,
                    AlertType: SecurityAlertType.EmailChanged,
                    Details: $"An administrator updated your Hotel Velora account email from {oldEmail} to {user.Email}.",
                    OccurredAtUtc: DateTime.UtcNow,
                    OldEmail: oldEmail,
                    NewEmail: user.Email,
                    ActionUrl: $"{GetFrontendBaseUrl()}/profile"
                );

                foreach (var recipient in new[] { oldEmail, user.Email }.Where(e => !string.IsNullOrWhiteSpace(e)).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    try
                    {
                        await _emailService.SendSecurityAlertAsync(recipient!, alertPayload);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Failed to send admin email-change security alert to {Email}", recipient);
                    }
                }

                await _notificationDispatcher.DispatchToUserAsync(
                    user.Id,
                    new NotificationDispatchRequest(
                        Title: "Security Alert: Email Updated",
                        Message: $"An administrator changed your account email to {user.Email}.",
                        Type: "warning",
                        Link: "/profile"
                    ),
                    NotificationCategory.SecurityAlerts,
                    saveToDatabase: true);
            }

            return Ok(new { message = "User updated successfully." });
        }

        // POST: api/users-management/{id}/roles
        [HttpPost("{id}/roles")]
        public async Task<IActionResult> AssignRoles(string id, [FromBody] AssignUserRolesRequestDto dto)
        {
            var (_, user, currentRoles, authErr) = await AuthorizeTargetMutationAsync(id, dto.Roles);
            if (authErr != null || user == null)
            {
                return authErr!;
            }

            // Remove from current roles
            if (currentRoles.Count > 0)
            {
                await _userManager.RemoveFromRolesAsync(user, currentRoles);
            }

            // Add new roles
            if (dto.Roles != null && dto.Roles.Count > 0)
            {
                var validRoles = new List<string>();
                foreach (var r in dto.Roles.Distinct())
                {
                    if (await _roleManager.RoleExistsAsync(r))
                    {
                        validRoles.Add(r);
                    }
                }

                if (validRoles.Count > 0)
                {
                    await _userManager.AddToRolesAsync(user, validRoles);
                }
            }

            await _auditService.LogAsync(
                action: "AssignRoles",
                category: "Roles",
                entityName: "ApplicationUser",
                entityId: id,
                details: $"Updated roles for user '{user.FullName}' ({user.Email}) from [{string.Join(", ", currentRoles)}] to [{string.Join(", ", dto.Roles ?? new List<string>())}]",
                oldValues: new { Roles = currentRoles },
                newValues: new { Roles = dto.Roles }
            );

            return Ok(new { message = "Roles assigned successfully.", roles = dto.Roles });
        }

        // POST: api/users-management/{id}/department
        [HttpPost("{id}/department")]
        public async Task<IActionResult> AssignDepartment(string id, [FromBody] AssignUserDepartmentRequestDto dto)
        {
            var (_, user, _, authErr) = await AuthorizeTargetMutationAsync(id);
            if (authErr != null || user == null)
            {
                return authErr!;
            }

            var oldDeptId = user.DepartmentId;
            user.DepartmentId = string.IsNullOrWhiteSpace(dto.DepartmentId) ? null : dto.DepartmentId;
            await _userManager.UpdateAsync(user);

            var linkedStaff = await _dbContext.StaffMembers.FirstOrDefaultAsync(s => s.UserId == id);
            if (linkedStaff != null)
            {
                linkedStaff.DepartmentId = user.DepartmentId;
                linkedStaff.UpdatedAt = DateTime.UtcNow;
                await _dbContext.SaveChangesAsync();
            }

            await _auditService.LogAsync(
                action: "AssignDepartment",
                category: "Users",
                entityName: "ApplicationUser",
                entityId: id,
                details: $"Updated department assignment for user '{user.FullName}'",
                oldValues: new { DepartmentId = oldDeptId },
                newValues: new { DepartmentId = user.DepartmentId }
            );

            return Ok(new { message = "Department updated successfully." });
        }

        // POST: api/users-management/{id}/reset-password
        [HttpPost("{id}/reset-password")]
        public async Task<IActionResult> ResetPassword(string id, [FromBody] ResetUserPasswordRequestDto dto)
        {
            if (string.IsNullOrWhiteSpace(dto.NewPassword) || dto.NewPassword.Length < 6)
            {
                return BadRequest(new { message = "Password must be at least 6 characters long." });
            }

            var (_, user, _, authErr) = await AuthorizeTargetMutationAsync(id);
            if (authErr != null || user == null)
            {
                return authErr!;
            }

            var token = await _userManager.GeneratePasswordResetTokenAsync(user);
            var result = await _userManager.ResetPasswordAsync(user, token, dto.NewPassword);

            if (!result.Succeeded)
            {
                return BadRequest(new { message = "Failed to reset password.", errors = result.Errors.Select(e => e.Description) });
            }

            await _auditService.LogAsync(
                action: "AdminResetPassword",
                category: "Security",
                entityName: "ApplicationUser",
                entityId: id,
                details: $"Administrator reset password for user '{user.FullName}' ({user.Email})"
            );

            if (!string.IsNullOrWhiteSpace(user.Email))
            {
                try
                {
                    await _emailService.SendSecurityAlertAsync(
                        user.Email,
                        new SecurityAlertEmailPayload(
                            RecipientName: user.FullName,
                            AlertType: SecurityAlertType.PasswordChanged,
                            Details: "An administrator reset the password for your Hotel Velora account.",
                            OccurredAtUtc: DateTime.UtcNow,
                            ActionUrl: $"{GetFrontendBaseUrl()}/profile"
                        ));
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to send admin password reset security alert to {Email}", user.Email);
                }
            }

            await _notificationDispatcher.DispatchToUserAsync(
                user.Id,
                new NotificationDispatchRequest(
                    Title: "Security Alert: Password Reset",
                    Message: "An administrator reset your account password.",
                    Type: "warning",
                    Link: "/profile"
                ),
                NotificationCategory.SecurityAlerts,
                saveToDatabase: true);

            return Ok(new { message = "Password reset successfully." });
        }

        // PATCH: api/users-management/{id}/status
        [HttpPatch("{id}/status")]
        public async Task<IActionResult> ToggleStatus(string id, [FromBody] ToggleUserStatusRequestDto dto)
        {
            var (_, user, _, authErr) = await AuthorizeTargetMutationAsync(id);
            if (authErr != null || user == null)
            {
                return authErr!;
            }

            var wasActive = user.LockoutEnd == null;
            if (dto.IsActive)
            {
                user.LockoutEnd = null;
            }
            else
            {
                user.LockoutEnabled = true;
                user.LockoutEnd = DateTimeOffset.UtcNow.AddYears(100);
            }

            await _userManager.UpdateAsync(user);

            await _auditService.LogAsync(
                action: "ToggleUserStatus",
                category: "Users",
                entityName: "ApplicationUser",
                entityId: id,
                details: $"{(dto.IsActive ? "Activated" : "Suspended")} user '{user.FullName}' ({user.Email})",
                oldValues: new { IsActive = wasActive },
                newValues: new { IsActive = dto.IsActive }
            );

            return Ok(new { message = dto.IsActive ? "User activated." : "User suspended.", isActive = dto.IsActive });
        }

        public sealed class VerifyPhoneRequestDto
        {
            public bool? Verified { get; set; }
        }

        // POST: api/users-management/{id}/verify-phone
        [HttpPost("{id}/verify-phone")]
        public async Task<IActionResult> VerifyPhone(string id, [FromBody] VerifyPhoneRequestDto? req)
        {
            var (_, user, _, authErr) = await AuthorizeTargetMutationAsync(id);
            if (authErr != null || user == null)
            {
                return authErr!;
            }

            var nextState = req?.Verified ?? !user.PhoneNumberConfirmed;
            user.PhoneNumberConfirmed = nextState;
            await _userManager.UpdateAsync(user);

            await _auditService.LogAsync(
                action: "ManualPhoneVerification",
                category: "UsersManagement",
                entityName: "ApplicationUser",
                entityId: user.Id,
                details: $"Staff manually marked phone number for {user.Email} as {(nextState ? "Verified" : "Unverified")} after phone confirmation.",
                newValues: new { PhoneNumberConfirmed = nextState }
            );

            return Ok(new
            {
                success = true,
                id = user.Id,
                phoneNumberConfirmed = user.PhoneNumberConfirmed,
                message = $"Phone number for {user.FullName} marked as {(nextState ? "Verified" : "Unverified")}."
            });
        }

        // DELETE: api/users-management/{id}
        [HttpDelete("{id}")]
        public async Task<IActionResult> DeleteUser(string id)
        {
            var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (currentUserId == id)
            {
                return BadRequest(new { message = "You cannot delete your own logged-in user account." });
            }

            var (_, user, roles, authErr) = await AuthorizeTargetMutationAsync(id);
            if (authErr != null || user == null)
            {
                return authErr!;
            }

            if (roles.Contains(Roles.SuperAdmin))
            {
                var superAdmins = await _userManager.GetUsersInRoleAsync(Roles.SuperAdmin);
                if (superAdmins.Count <= 1)
                {
                    return BadRequest(new { message = "Cannot delete the sole SuperAdmin account." });
                }
            }

            // Unlink any staff record
            var linkedStaff = await _dbContext.StaffMembers.Where(s => s.UserId == id).ToListAsync();
            foreach (var s in linkedStaff)
            {
                s.UserId = null;
            }
            await _dbContext.SaveChangesAsync();

            var deletedEmail = user.Email;
            var deletedName = user.FullName;

            var result = await _userManager.DeleteAsync(user);
            if (!result.Succeeded)
            {
                return BadRequest(new { message = "Failed to delete user.", errors = result.Errors.Select(e => e.Description) });
            }

            await _auditService.LogAsync(
                action: "DeleteUser",
                category: "Users",
                entityName: "ApplicationUser",
                entityId: id,
                details: $"Deleted user account '{deletedName}' ({deletedEmail})",
                oldValues: new { Email = deletedEmail, FullName = deletedName, Roles = roles }
            );

            if (!string.IsNullOrWhiteSpace(deletedEmail))
            {
                try
                {
                    await _emailService.SendSecurityAlertAsync(
                        deletedEmail,
                        new SecurityAlertEmailPayload(
                            RecipientName: deletedName,
                            AlertType: SecurityAlertType.AccountDeleted,
                            Details: "Your Hotel Velora account has been deleted by an administrator.",
                            OccurredAtUtc: DateTime.UtcNow
                        ));
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to send admin account deletion security alert to {Email}", deletedEmail);
                }
            }

            return Ok(new { message = $"User '{deletedName}' deleted successfully." });
        }
    }
}
