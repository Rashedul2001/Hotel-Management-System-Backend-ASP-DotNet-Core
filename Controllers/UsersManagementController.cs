using Hotel_Management_System_Backend_dotNet.Common.Constants;
using Hotel_Management_System_Backend_dotNet.Common.Text;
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

        private static (List<string> CanonicalRoles, string? ErrorMessage) ValidateAndNormalizeRoles(IEnumerable<string>? requestedRoles)
        {
            var input = (requestedRoles ?? Enumerable.Empty<string>())
                .Where(r => !string.IsNullOrWhiteSpace(r))
                .Select(r => r.Trim())
                .ToList();

            if (input.Count == 0)
            {
                return (new List<string>(), "At least one system role must be assigned.");
            }

            var canonical = new List<string>();
            foreach (var raw in input)
            {
                var norm = Roles.NormalizeCanonicalRole(raw);
                if (norm is null)
                {
                    return (new List<string>(), $"Role '{raw}' is not allowed. Only the 8 fixed system roles are supported.");
                }
                if (!canonical.Contains(norm, StringComparer.OrdinalIgnoreCase))
                {
                    canonical.Add(norm);
                }
            }

            if (canonical.Contains(Roles.Guest, StringComparer.OrdinalIgnoreCase) && canonical.Any(Roles.IsPmsRole))
            {
                return (new List<string>(), "Guest role cannot be combined with internal PMS roles.");
            }

            return (canonical, null);
        }

        private async Task<string> GenerateNextStaffCodeAsync()
        {
            var count = await _dbContext.StaffMembers.CountAsync();
            var code = $"STF-{1001 + count}";
            while (await _dbContext.StaffMembers.AnyAsync(s => s.StaffCode == code))
            {
                count++;
                code = $"STF-{1001 + count}";
            }
            return code;
        }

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
            [FromQuery] bool excludeGuests = false,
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

            var allUsers = await query
                .OrderBy(u => u.FullName)
                .ToListAsync();

            var userIds = allUsers.Select(u => u.Id).ToList();
            var staffMembers = await _dbContext.StaffMembers
                .Include(s => s.Department)
                .Include(s => s.Designation)
                .Where(s => s.UserId != null && userIds.Contains(s.UserId))
                .ToListAsync();

            var caller = await _pmsAccess.GetCallerContextAsync(User);
            var filteredUsers = new List<ManagedUserDto>();

            foreach (var user in allUsers)
            {
                var roles = (await _userManager.GetRolesAsync(user)).ToList();

                if (excludeGuests &&
                    (roles.Any(r => r.Equals(Roles.Guest, StringComparison.OrdinalIgnoreCase)) ||
                     !roles.Any(Roles.IsPmsRole)))
                {
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(role) && role.ToLower() != "all")
                {
                    if (!roles.Any(r => r.Equals(role, StringComparison.OrdinalIgnoreCase)))
                    {
                        continue;
                    }
                }

                var linkedStaff = staffMembers.FirstOrDefault(s => s.UserId == user.Id);
                var effectiveDept = user.Department ?? linkedStaff?.Department;
                var isLockedOut = user.LockoutEnd.HasValue && user.LockoutEnd > DateTimeOffset.UtcNow;
                var isSuperAdminUser = roles.Any(r => r.Equals(Roles.SuperAdmin, StringComparison.OrdinalIgnoreCase));

                filteredUsers.Add(new ManagedUserDto
                {
                    Id = user.Id,
                    FullName = user.FullName,
                    Email = user.Email ?? string.Empty,
                    UserName = user.UserName ?? string.Empty,
                    PhoneNumber = user.PhoneNumber,
                    ProfilePictureUrl = user.ProfilePictureUrl,
                    Roles = roles,
                    DepartmentId = user.DepartmentId ?? linkedStaff?.DepartmentId,
                    DepartmentName = effectiveDept?.Name,
                    DepartmentCode = effectiveDept?.Code,
                    DepartmentScope = effectiveDept?.ScopeKey,
                    LinkedStaffId = linkedStaff?.Id,
                    LinkedStaffCode = linkedStaff?.StaffCode,
                    LinkedStaffName = linkedStaff?.FullName,
                    LinkedStaffStatus = linkedStaff?.Status,
                    DesignationId = linkedStaff?.DesignationId,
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

            var clampedLimit = Math.Clamp(limit, 1, 200);
            var totalCount = filteredUsers.Count;
            var activeCount = filteredUsers.Count(u => u.IsActive);
            var totalPages = Math.Max(1, (int)Math.Ceiling(totalCount / (double)clampedLimit));
            var safePage = Math.Clamp(page, 1, totalPages);
            var pagedItems = filteredUsers
                .Skip((safePage - 1) * clampedLimit)
                .Take(clampedLimit)
                .ToList();

            return Ok(new
            {
                total = totalCount,
                activeCount,
                page = safePage,
                limit = clampedLimit,
                totalPages,
                items = pagedItems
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

            var effectiveDept = user.Department ?? linkedStaff?.Department;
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
                DepartmentName = effectiveDept?.Name,
                DepartmentCode = effectiveDept?.Code,
                DepartmentScope = effectiveDept?.ScopeKey,
                LinkedStaffId = linkedStaff?.Id,
                LinkedStaffCode = linkedStaff?.StaffCode,
                LinkedStaffName = linkedStaff?.FullName,
                LinkedStaffStatus = linkedStaff?.Status,
                DesignationId = linkedStaff?.DesignationId,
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
            var rawRoles = dto.Roles != null && dto.Roles.Count > 0 ? dto.Roles : new List<string> { Roles.Staff };
            var (requestedRoles, roleErr) = ValidateAndNormalizeRoles(rawRoles);
            if (roleErr != null)
            {
                return BadRequest(new { message = roleErr });
            }

            if (caller?.IsSuperAdmin != true &&
                requestedRoles.Any(r => string.Equals(r, Roles.SuperAdmin, StringComparison.OrdinalIgnoreCase)))
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { message = "Only SuperAdmin can assign the SuperAdmin role." });
            }

            var deptId = string.IsNullOrWhiteSpace(dto.DepartmentId) ? null : dto.DepartmentId.Trim();
            if (!string.IsNullOrWhiteSpace(deptId) && !await _dbContext.Departments.AnyAsync(d => d.Id == deptId))
            {
                return BadRequest(new { message = $"Department '{deptId}' does not exist." });
            }

            var desigId = string.IsNullOrWhiteSpace(dto.DesignationId) ? null : dto.DesignationId.Trim();
            Designation? designation = null;
            if (!string.IsNullOrWhiteSpace(desigId))
            {
                designation = await _dbContext.Designations.FindAsync(desigId);
                if (designation is null)
                {
                    return BadRequest(new { message = $"Designation '{desigId}' does not exist." });
                }
                if (string.IsNullOrWhiteSpace(deptId) && !string.IsNullOrWhiteSpace(designation.DepartmentId))
                {
                    deptId = designation.DepartmentId;
                }
            }

            StaffMember? staffToLink = null;
            if (!string.IsNullOrWhiteSpace(dto.LinkedStaffId))
            {
                staffToLink = await _dbContext.StaffMembers.FindAsync(dto.LinkedStaffId.Trim());
                if (staffToLink is null)
                {
                    return NotFound(new { message = $"Staff profile '{dto.LinkedStaffId}' was not found." });
                }
                if (!string.IsNullOrWhiteSpace(staffToLink.UserId))
                {
                    return Conflict(new { message = $"Staff member '{staffToLink.FullName}' ({staffToLink.StaffCode}) is already linked to another user." });
                }
                if (string.IsNullOrWhiteSpace(deptId) && !string.IsNullOrWhiteSpace(staffToLink.DepartmentId))
                {
                    deptId = staffToLink.DepartmentId;
                }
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
                DepartmentId = deptId,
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

            foreach (var r in requestedRoles)
            {
                if (await _roleManager.RoleExistsAsync(r))
                {
                    await _userManager.AddToRoleAsync(user, r);
                }
            }

            // Two-way link or auto-create Staff profile when requested
            if (staffToLink != null)
            {
                var (first, last) = NameHelper.SplitFullName(user.FullName);
                staffToLink.UserId = user.Id;
                staffToLink.FirstName = first;
                staffToLink.LastName = last;
                staffToLink.Email = user.Email ?? staffToLink.Email;
                if (!string.IsNullOrWhiteSpace(user.PhoneNumber)) staffToLink.Phone = user.PhoneNumber;
                staffToLink.DepartmentId = user.DepartmentId ?? staffToLink.DepartmentId;
                if (!string.IsNullOrWhiteSpace(desigId)) staffToLink.DesignationId = desigId;
                staffToLink.Status = dto.IsActive ? "Active" : "Suspended";
                staffToLink.UpdatedAt = DateTime.UtcNow;
                await _dbContext.SaveChangesAsync();
            }
            else if (dto.CreateStaffProfile && requestedRoles.Any(Roles.IsPmsRole))
            {
                var (first, last) = NameHelper.SplitFullName(user.FullName);
                var newStaff = new StaffMember
                {
                    StaffCode = await GenerateNextStaffCodeAsync(),
                    FirstName = first,
                    LastName = last,
                    Email = email,
                    Phone = string.IsNullOrWhiteSpace(user.PhoneNumber) ? "Not Provided" : user.PhoneNumber,
                    DepartmentId = deptId,
                    DesignationId = desigId,
                    EmploymentType = "Full-time",
                    Status = dto.IsActive ? "Active" : "Suspended",
                    HireDate = DateTime.UtcNow,
                    Shift = designation?.DefaultShift ?? "Morning (7:00 AM - 3:30 PM)",
                    Salary = designation?.BaseSalary,
                    UserId = user.Id,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                };
                _dbContext.StaffMembers.Add(newStaff);
                await _dbContext.SaveChangesAsync();
            }

            await _auditService.LogAsync(
                action: "CreateUser",
                category: "Users",
                entityName: "ApplicationUser",
                entityId: user.Id,
                details: $"Created user '{user.FullName}' ({user.Email}) with roles: {string.Join(", ", requestedRoles)}",
                newValues: new { user.Email, user.FullName, Roles = requestedRoles, user.DepartmentId, LinkedStaffId = staffToLink?.Id, dto.CreateStaffProfile }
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

            var deptId = string.IsNullOrWhiteSpace(dto.DepartmentId) ? null : dto.DepartmentId.Trim();
            if (!string.IsNullOrWhiteSpace(deptId) && !await _dbContext.Departments.AnyAsync(d => d.Id == deptId))
            {
                return BadRequest(new { message = $"Department '{deptId}' does not exist." });
            }

            var desigId = string.IsNullOrWhiteSpace(dto.DesignationId) ? null : dto.DesignationId.Trim();
            if (!string.IsNullOrWhiteSpace(desigId) && !await _dbContext.Designations.AnyAsync(d => d.Id == desigId))
            {
                return BadRequest(new { message = $"Designation '{desigId}' does not exist." });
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
            user.DepartmentId = deptId;

            if (dto.IsActive)
            {
                user.LockoutEnd = null;
            }
            else
            {
                user.LockoutEnabled = true;
                user.LockoutEnd = DateTimeOffset.UtcNow.AddYears(100);
            }

            // Handle Staff linkage updates before finalizing user update
            if (dto.UnlinkStaff)
            {
                var oldStaff = await _dbContext.StaffMembers.Where(s => s.UserId == id).ToListAsync();
                foreach (var s in oldStaff)
                {
                    s.UserId = null;
                    s.UpdatedAt = DateTime.UtcNow;
                }
                await _dbContext.SaveChangesAsync();
            }
            else if (!string.IsNullOrWhiteSpace(dto.LinkedStaffId))
            {
                var targetStaff = await _dbContext.StaffMembers.FindAsync(dto.LinkedStaffId.Trim());
                if (targetStaff is null)
                {
                    return NotFound(new { message = $"Staff member '{dto.LinkedStaffId}' was not found." });
                }
                if (!string.IsNullOrWhiteSpace(targetStaff.UserId) && targetStaff.UserId != id)
                {
                    return Conflict(new { message = $"Staff member '{targetStaff.FullName}' ({targetStaff.StaffCode}) is already linked to a different user." });
                }

                var oldStaff = await _dbContext.StaffMembers.Where(s => s.UserId == id && s.Id != targetStaff.Id).ToListAsync();
                foreach (var s in oldStaff)
                {
                    s.UserId = null;
                    s.UpdatedAt = DateTime.UtcNow;
                }

                var (first, last) = NameHelper.SplitFullName(user.FullName);
                targetStaff.UserId = id;
                targetStaff.FirstName = first;
                targetStaff.LastName = last;
                targetStaff.Email = user.Email ?? targetStaff.Email;
                if (!string.IsNullOrWhiteSpace(user.PhoneNumber)) targetStaff.Phone = user.PhoneNumber;
                targetStaff.DepartmentId = user.DepartmentId ?? targetStaff.DepartmentId;
                if (!string.IsNullOrWhiteSpace(desigId)) targetStaff.DesignationId = desigId;
                targetStaff.Status = dto.IsActive
                    ? (string.Equals(targetStaff.Status, "Suspended", StringComparison.OrdinalIgnoreCase) ? "Active" : targetStaff.Status)
                    : "Suspended";
                targetStaff.UpdatedAt = DateTime.UtcNow;
                user.DepartmentId = targetStaff.DepartmentId;
                await _dbContext.SaveChangesAsync();
            }
            else
            {
                var linked = await _dbContext.StaffMembers.FirstOrDefaultAsync(s => s.UserId == id);
                if (linked != null)
                {
                    var (first, last) = NameHelper.SplitFullName(user.FullName);
                    linked.FirstName = first;
                    linked.LastName = last;
                    linked.Email = user.Email ?? linked.Email;
                    if (!string.IsNullOrWhiteSpace(user.PhoneNumber)) linked.Phone = user.PhoneNumber;
                    linked.DepartmentId = user.DepartmentId;
                    if (!string.IsNullOrWhiteSpace(desigId)) linked.DesignationId = desigId;
                    linked.Status = dto.IsActive
                        ? (string.Equals(linked.Status, "Suspended", StringComparison.OrdinalIgnoreCase) ? "Active" : linked.Status)
                        : "Suspended";
                    linked.UpdatedAt = DateTime.UtcNow;

                    var headed = await _dbContext.Departments.Where(d => d.HeadStaffId == linked.Id).ToListAsync();
                    foreach (var d in headed)
                    {
                        d.HeadOfDepartment = linked.FullName;
                    }

                    await _dbContext.SaveChangesAsync();
                }
            }

            var updateResult = await _userManager.UpdateAsync(user);
            if (!updateResult.Succeeded)
            {
                return BadRequest(new { message = "Failed to update user.", errors = updateResult.Errors.Select(e => e.Description) });
            }

            await _auditService.LogAsync(
                action: "UpdateUser",
                category: "Users",
                entityName: "ApplicationUser",
                entityId: id,
                details: $"Updated user profile for '{user.FullName}' ({user.Email})",
                oldValues: oldValues,
                newValues: new { user.Email, user.FullName, user.PhoneNumber, user.DepartmentId, dto.IsActive, dto.LinkedStaffId, dto.UnlinkStaff }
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
            var (canonicalRoles, roleErr) = ValidateAndNormalizeRoles(dto.Roles);
            if (roleErr != null)
            {
                return BadRequest(new { message = roleErr });
            }

            var (_, user, currentRoles, authErr) = await AuthorizeTargetMutationAsync(id, canonicalRoles);
            if (authErr != null || user == null)
            {
                return authErr!;
            }

            if (currentRoles.Count > 0)
            {
                await _userManager.RemoveFromRolesAsync(user, currentRoles);
            }

            var validRoles = new List<string>();
            foreach (var r in canonicalRoles)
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

            if (!validRoles.Any(r => Roles.PmsRoles.Contains(r, StringComparer.OrdinalIgnoreCase)))
            {
                var linkedStaff = await _dbContext.StaffMembers.Where(s => s.UserId == id).ToListAsync();
                if (linkedStaff.Count > 0)
                {
                    foreach (var s in linkedStaff)
                    {
                        s.UserId = null;
                        s.UpdatedAt = DateTime.UtcNow;
                    }
                    await _dbContext.SaveChangesAsync();
                }
            }

            await _auditService.LogAsync(
                action: "AssignRoles",
                category: "Roles",
                entityName: "ApplicationUser",
                entityId: id,
                details: $"Updated roles for user '{user.FullName}' ({user.Email}) from [{string.Join(", ", currentRoles)}] to [{string.Join(", ", validRoles)}]",
                oldValues: new { Roles = currentRoles },
                newValues: new { Roles = validRoles }
            );

            return Ok(new { message = "Roles assigned successfully.", roles = validRoles });
        }

        // POST: api/users-management/{id}/department
        [HttpPost("{id}/department")]
        public async Task<IActionResult> AssignDepartment(string id, [FromBody] AssignUserDepartmentRequestDto dto)
        {
            var (_, user, targetRoles, authErr) = await AuthorizeTargetMutationAsync(id);
            if (authErr != null || user == null)
            {
                return authErr!;
            }

            if (targetRoles.Any(r => r.Equals(Roles.Guest, StringComparison.OrdinalIgnoreCase)) ||
                !targetRoles.Any(Roles.IsPmsRole))
            {
                return BadRequest(new { message = "Guest accounts cannot be assigned to internal hotel departments." });
            }

            var deptId = string.IsNullOrWhiteSpace(dto.DepartmentId) ? null : dto.DepartmentId.Trim();
            if (!string.IsNullOrWhiteSpace(deptId) && !await _dbContext.Departments.AnyAsync(d => d.Id == deptId))
            {
                return BadRequest(new { message = $"Department '{deptId}' does not exist." });
            }

            var oldDeptId = user.DepartmentId;
            user.DepartmentId = deptId;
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

            // Reverse sync account lock status back to linked StaffMember
            var linkedStaff = await _dbContext.StaffMembers.FirstOrDefaultAsync(s => s.UserId == id);
            if (linkedStaff != null)
            {
                if (!dto.IsActive)
                {
                    linkedStaff.Status = "Suspended";
                }
                else if (string.Equals(linkedStaff.Status, "Suspended", StringComparison.OrdinalIgnoreCase))
                {
                    linkedStaff.Status = "Active";
                }
                linkedStaff.UpdatedAt = DateTime.UtcNow;
                await _dbContext.SaveChangesAsync();
            }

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

            var hasActiveBookings = await _dbContext.Bookings.AnyAsync(
                b => b.UserId == id && (b.Status == BookingStatus.Confirmed || b.Status == BookingStatus.CheckedIn));
            if (hasActiveBookings)
            {
                return BadRequest(new { message = "Cannot delete a user with active Confirmed or CheckedIn bookings." });
            }

            // Unlink any staff record
            var linkedStaff = await _dbContext.StaffMembers.Where(s => s.UserId == id).ToListAsync();
            foreach (var s in linkedStaff)
            {
                s.UserId = null;
                s.UpdatedAt = DateTime.UtcNow;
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
