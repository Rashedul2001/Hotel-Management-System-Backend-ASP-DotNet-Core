using Hotel_Management_System_Backend_dotNet.Common.Text;
using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.DTOs.Staff;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Entities.Authorization;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Controllers
{
    [Route("api/staff")]
    [ApiController]
    [Authorize(Policy = "StaffAccess")]
    public class StaffController(
        ApplicationDbContext dbContext,
        UserManager<ApplicationUser> userManager,
        RoleManager<IdentityRole> roleManager,
        IPmsAccessService pmsAccess,
        IAuditService auditService) : ControllerBase
    {
        private readonly ApplicationDbContext _dbContext = dbContext;
        private readonly UserManager<ApplicationUser> _userManager = userManager;
        private readonly RoleManager<IdentityRole> _roleManager = roleManager;
        private readonly IPmsAccessService _pmsAccess = pmsAccess;
        private readonly IAuditService _auditService = auditService;

        private static bool IsInactiveStaffStatus(string? status) =>
            string.Equals(status, "Suspended", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(status, "Terminated", StringComparison.OrdinalIgnoreCase);

        private async Task SyncDepartmentHeadNameAsync(StaffMember staff)
        {
            var headedDepartments = await _dbContext.Departments
                .Where(d => d.HeadStaffId == staff.Id)
                .ToListAsync();

            foreach (var dept in headedDepartments)
            {
                dept.HeadOfDepartment = staff.FullName;
                dept.UpdatedAt = DateTime.UtcNow;
            }
        }

        private async Task AssignCanonicalPortalRoleAsync(ApplicationUser user, string targetRole, bool replaceExistingNonSuperAdmin)
        {
            var canonical = Roles.NormalizeCanonicalRole(targetRole) ?? Roles.Staff;
            if (!await _roleManager.RoleExistsAsync(canonical)) return;

            var currentRoles = (await _userManager.GetRolesAsync(user)).ToList();
            if (replaceExistingNonSuperAdmin)
            {
                var toRemove = currentRoles
                    .Where(r => !string.Equals(r, Roles.SuperAdmin, StringComparison.OrdinalIgnoreCase) &&
                                !string.Equals(r, canonical, StringComparison.OrdinalIgnoreCase))
                    .ToList();
                if (toRemove.Count > 0)
                {
                    await _userManager.RemoveFromRolesAsync(user, toRemove);
                }
            }
            else if (currentRoles.Contains(Roles.Guest, StringComparer.OrdinalIgnoreCase) &&
                     !string.Equals(canonical, Roles.Guest, StringComparison.OrdinalIgnoreCase))
            {
                await _userManager.RemoveFromRoleAsync(user, Roles.Guest);
            }

            if (!await _userManager.IsInRoleAsync(user, canonical))
            {
                await _userManager.AddToRoleAsync(user, canonical);
            }
        }

        private async Task<StaffMemberDto> MapStaffDtoAsync(StaffMember s, PmsCallerContext? caller)
        {
            List<string> userRoles = new();
            bool isAccountActive = true;
            if (s.User != null)
            {
                userRoles = (await _userManager.GetRolesAsync(s.User)).ToList();
                isAccountActive = !(s.User.LockoutEnd.HasValue && s.User.LockoutEnd > DateTimeOffset.UtcNow);
            }

            var isSelf = caller != null && !string.IsNullOrWhiteSpace(s.UserId) &&
                         string.Equals(s.UserId, caller.UserId, StringComparison.Ordinal);
            var canViewFinancials = caller?.IsAdmin == true || caller?.IsFinanceManager == true || isSelf;

            var baseSalary = s.Salary ?? s.Designation?.BaseSalary ?? 0m;
            var netSalary = Math.Max(0m, baseSalary + s.BonusAllowance - s.Deductions);
            var isSuperAdmin = userRoles.Any(r => r.Equals(Roles.SuperAdmin, StringComparison.OrdinalIgnoreCase));

            return new StaffMemberDto
            {
                Id = s.Id,
                StaffCode = s.StaffCode,
                FullName = s.FullName,
                Email = s.Email,
                Phone = s.Phone,
                EmergencyContact = s.EmergencyContact,
                EmergencyPhone = s.EmergencyPhone,
                DepartmentId = s.DepartmentId,
                DepartmentName = s.Department?.Name,
                DepartmentCode = s.Department?.Code,
                DepartmentScope = s.Department?.ScopeKey,
                DesignationId = s.DesignationId,
                DesignationTitle = s.Designation?.Title,
                DesignationLevel = s.Designation?.Level,
                DesignationDefaultRole = s.Designation?.DefaultRole,
                EmploymentType = s.EmploymentType,
                Status = s.Status,
                HireDate = s.HireDate,
                LeavingDate = s.LeavingDate,
                Shift = s.Shift,
                Salary = canViewFinancials ? s.Salary : null,
                BonusAllowance = canViewFinancials ? s.BonusAllowance : 0m,
                Deductions = canViewFinancials ? s.Deductions : 0m,
                NetSalary = canViewFinancials ? netSalary : 0m,
                IsSalaryRedacted = !canViewFinancials,
                PaymentMethod = s.PaymentMethod,
                BankName = canViewFinancials ? s.BankName : null,
                BankAccountNumber = canViewFinancials ? s.BankAccountNumber : null,
                BankRoutingOrBranch = canViewFinancials ? s.BankRoutingOrBranch : null,
                NationalId = canViewFinancials ? s.NationalId : null,
                TaxId = canViewFinancials ? s.TaxId : null,
                LastPaidAt = s.LastPaidAt,
                Address = s.Address,
                Notes = s.Notes,
                UserId = s.UserId,
                UserEmail = s.User?.Email,
                UserFullName = s.User?.FullName,
                HasPortalAccess = !string.IsNullOrWhiteSpace(s.UserId),
                Roles = userRoles,
                IsAccountActive = isAccountActive,
                IsProtectedSuperAdmin = isSuperAdmin && caller?.IsSuperAdmin != true,
                CreatedAt = s.CreatedAt,
                UpdatedAt = s.UpdatedAt
            };
        }

        private static IEnumerable<StaffMember> FilterStaffByCallerScope(
            IEnumerable<StaffMember> source,
            PmsCallerContext caller)
        {
            if (caller.IsAdmin) return source;
            return source.Where(s =>
                caller.CanAccessDepartmentRecord(
                    s.DepartmentId,
                    s.Department?.ScopeKey,
                    s.Department?.Name));
        }

        // GET: api/staff/me (Self-service HR profile & payslips for logged-in staff/managers)
        [HttpGet("me")]
        public async Task<IActionResult> GetMyStaffProfile(CancellationToken cancellationToken)
        {
            var caller = await _pmsAccess.GetCallerContextAsync(User, cancellationToken);
            if (caller is null) return Unauthorized();

            var staff = await _dbContext.StaffMembers
                .AsNoTracking()
                .Include(s => s.Department)
                .Include(s => s.Designation)
                .Include(s => s.User)
                .FirstOrDefaultAsync(s => s.UserId == caller.UserId, cancellationToken);

            if (staff is null)
            {
                return Ok(new
                {
                    linked = false,
                    staff = (StaffMemberDto?)null,
                    payslips = Array.Empty<object>()
                });
            }

            var staffDto = await MapStaffDtoAsync(staff, caller);
            var payslips = await _dbContext.SalaryPayments
                .AsNoTracking()
                .Where(p => p.StaffMemberId == staff.Id)
                .OrderByDescending(p => p.PaidAt)
                .Take(12)
                .Select(p => new
                {
                    p.Id,
                    p.PayPeriod,
                    p.BaseSalary,
                    p.Bonus,
                    p.Deductions,
                    p.NetAmount,
                    p.PaymentMethod,
                    p.Status,
                    p.Notes,
                    p.PaidAt
                })
                .ToListAsync(cancellationToken);

            return Ok(new
            {
                linked = true,
                staff = staffDto,
                payslips
            });
        }

        // GET: api/staff
        [HttpGet]
        [Authorize(Policy = "ManagerAccess")]
        public async Task<IActionResult> GetStaff(
            [FromQuery] string? search,
            [FromQuery] string? departmentId,
            [FromQuery] string? status,
            [FromQuery] string? employmentType,
            [FromQuery] string? shift,
            [FromQuery] bool? unlinkedOnly,
            [FromQuery] int page = 1,
            [FromQuery] int limit = 50)
        {
            var caller = await _pmsAccess.GetCallerContextAsync(User);
            if (caller is null) return Unauthorized();

            var query = _dbContext.StaffMembers
                .AsNoTracking()
                .Include(s => s.Department)
                .Include(s => s.Designation)
                .Include(s => s.User)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                query = query.Where(s =>
                    (s.FirstName + " " + s.LastName).ToLower().Contains(term) ||
                    s.FirstName.ToLower().Contains(term) ||
                    s.LastName.ToLower().Contains(term) ||
                    s.StaffCode.ToLower().Contains(term) ||
                    s.Email.ToLower().Contains(term) ||
                    s.Phone.ToLower().Contains(term) ||
                    (s.Designation != null && s.Designation.Title.ToLower().Contains(term)) ||
                    (s.Department != null && s.Department.Name.ToLower().Contains(term))
                );
            }

            if (!string.IsNullOrWhiteSpace(departmentId))
            {
                query = query.Where(s => s.DepartmentId == departmentId);
            }

            if (!string.IsNullOrWhiteSpace(status) && status.ToLower() != "all")
            {
                query = query.Where(s => s.Status.ToLower() == status.ToLower());
            }

            if (!string.IsNullOrWhiteSpace(employmentType) && employmentType.ToLower() != "all")
            {
                query = query.Where(s => s.EmploymentType.ToLower() == employmentType.ToLower());
            }

            if (!string.IsNullOrWhiteSpace(shift) && shift.ToLower() != "all")
            {
                query = query.Where(s => s.Shift != null && s.Shift.ToLower().Contains(shift.ToLower()));
            }

            if (unlinkedOnly == true)
            {
                query = query.Where(s => s.UserId == null);
            }

            var allMatching = await query
                .OrderBy(s => s.StaffCode)
                .ToListAsync();

            // Strictly scope non-admin managers to their own department(s)
            var scopedList = FilterStaffByCallerScope(allMatching, caller).ToList();
            var totalCount = scopedList.Count;
            var paged = scopedList
                .Skip(Math.Max(0, (page - 1) * limit))
                .Take(Math.Clamp(limit, 1, 200))
                .ToList();

            var staffList = new List<StaffMemberDto>(paged.Count);
            foreach (var entity in paged)
            {
                staffList.Add(await MapStaffDtoAsync(entity, caller));
            }

            return Ok(new
            {
                total = totalCount,
                page,
                limit,
                items = staffList
            });
        }

        // GET: api/staff/summary
        [HttpGet("summary")]
        [Authorize(Policy = "ManagerAccess")]
        public async Task<IActionResult> GetStaffSummary()
        {
            var caller = await _pmsAccess.GetCallerContextAsync(User);
            if (caller is null) return Unauthorized();

            var allStaff = await _dbContext.StaffMembers
                .AsNoTracking()
                .Include(s => s.Department)
                .ToListAsync();

            var staff = FilterStaffByCallerScope(allStaff, caller).ToList();

            var totalStaff = staff.Count;
            var activeStaff = staff.Count(s => s.Status.Equals("Active", StringComparison.OrdinalIgnoreCase));
            var onLeaveStaff = staff.Count(s => s.Status.Equals("On Leave", StringComparison.OrdinalIgnoreCase));
            var probationStaff = staff.Count(s => s.Status.Equals("Probation", StringComparison.OrdinalIgnoreCase));

            var totalDepartments = caller.IsAdmin
                ? await _dbContext.Departments.CountAsync()
                : staff.Where(s => s.DepartmentId != null).Select(s => s.DepartmentId).Distinct().Count();

            var byDept = staff
                .GroupBy(s => s.Department != null ? s.Department.Name : "Unassigned")
                .ToDictionary(g => g.Key, g => g.Count());

            var byShift = staff
                .GroupBy(s => string.IsNullOrWhiteSpace(s.Shift) ? "Unassigned" : s.Shift)
                .ToDictionary(g => g.Key, g => g.Count());

            return Ok(new StaffSummaryDto
            {
                TotalStaff = totalStaff,
                ActiveStaff = activeStaff,
                OnLeaveStaff = onLeaveStaff,
                ProbationStaff = probationStaff,
                TotalDepartments = totalDepartments,
                StaffByDepartment = byDept,
                StaffByShift = byShift
            });
        }

        // GET: api/staff/{id}
        [HttpGet("{id}")]
        [Authorize(Policy = "ManagerAccess")]
        public async Task<IActionResult> GetStaffById(string id)
        {
            var caller = await _pmsAccess.GetCallerContextAsync(User);
            if (caller is null) return Unauthorized();

            var s = await _dbContext.StaffMembers
                .AsNoTracking()
                .Include(x => x.Department)
                .Include(x => x.Designation)
                .Include(x => x.User)
                .FirstOrDefaultAsync(x => x.Id == id);

            if (s == null)
            {
                return NotFound(new { message = $"Staff member with ID '{id}' was not found." });
            }

            if (!caller.CanAccessDepartmentRecord(s.DepartmentId, s.Department?.ScopeKey, s.Department?.Name))
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { message = "You can only view staff profiles within your assigned department." });
            }

            return Ok(await MapStaffDtoAsync(s, caller));
        }

        // POST: api/staff
        [HttpPost]
        [Authorize(Policy = "AdminOnly")]
        public async Task<IActionResult> CreateStaff([FromBody] CreateOrUpdateStaffDto dto)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            var caller = await _pmsAccess.GetCallerContextAsync(User);

            // Validate department and designation consistency
            var deptId = string.IsNullOrWhiteSpace(dto.DepartmentId) ? null : dto.DepartmentId.Trim();
            var desigId = string.IsNullOrWhiteSpace(dto.DesignationId) ? null : dto.DesignationId.Trim();

            Designation? designation = null;
            if (!string.IsNullOrWhiteSpace(desigId))
            {
                designation = await _dbContext.Designations.FindAsync(desigId);
                if (designation is null)
                {
                    return BadRequest(new { message = $"Selected designation '{desigId}' does not exist." });
                }

                if (string.IsNullOrWhiteSpace(deptId) && !string.IsNullOrWhiteSpace(designation.DepartmentId))
                {
                    deptId = designation.DepartmentId;
                }
                else if (!string.IsNullOrWhiteSpace(deptId) &&
                         !string.IsNullOrWhiteSpace(designation.DepartmentId) &&
                         !string.Equals(deptId, designation.DepartmentId, StringComparison.OrdinalIgnoreCase))
                {
                    return BadRequest(new { message = $"Designation '{designation.Title}' belongs to a different department than selected." });
                }
            }

            if (!string.IsNullOrWhiteSpace(deptId) && !await _dbContext.Departments.AnyAsync(d => d.Id == deptId))
            {
                return BadRequest(new { message = $"Selected department '{deptId}' does not exist." });
            }

            // Default portal role from Designation.DefaultRole if omitted, strictly canonical PMS roles only
            var rawRole = string.IsNullOrWhiteSpace(dto.Role)
                ? (designation?.DefaultRole ?? Roles.Staff)
                : dto.Role.Trim();

            var requestedRole = Roles.NormalizeCanonicalRole(rawRole);
            if (requestedRole is null || !Roles.IsPmsRole(requestedRole))
            {
                return BadRequest(new { message = $"Invalid staff portal role '{rawRole}'. Allowed roles: {string.Join(", ", Roles.PmsRoles)}." });
            }

            if (caller?.IsSuperAdmin != true &&
                string.Equals(requestedRole, Roles.SuperAdmin, StringComparison.OrdinalIgnoreCase))
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { message = "Only SuperAdmin can assign the SuperAdmin role." });
            }

            // Generate StaffCode if not provided
            var staffCode = dto.StaffCode?.Trim().ToUpper();
            if (string.IsNullOrWhiteSpace(staffCode))
            {
                var count = await _dbContext.StaffMembers.CountAsync();
                staffCode = $"STF-{1001 + count}";
                while (await _dbContext.StaffMembers.AnyAsync(s => s.StaffCode == staffCode))
                {
                    count++;
                    staffCode = $"STF-{1001 + count}";
                }
            }
            else
            {
                var codeExists = await _dbContext.StaffMembers.AnyAsync(s => s.StaffCode == staffCode);
                if (codeExists)
                {
                    return Conflict(new { message = $"Staff code '{staffCode}' is already in use." });
                }
            }

            var normalizedEmail = dto.Email.Trim().ToLower();
            var fullName = dto.FullName.Trim();
            if (string.IsNullOrWhiteSpace(fullName))
            {
                return BadRequest(new { message = "Staff full name is required." });
            }
            var (firstName, lastName) = NameHelper.SplitFullName(fullName);
            var resolvedUserId = string.IsNullOrWhiteSpace(dto.UserId) ? null : dto.UserId.Trim();
            string? temporaryPassword = null;

            if (!string.IsNullOrWhiteSpace(resolvedUserId))
            {
                if (caller?.IsSuperAdmin != true && await _pmsAccess.IsTargetProtectedSuperAdminAsync(resolvedUserId))
                {
                    return StatusCode(StatusCodes.Status403Forbidden, new { message = "Admin cannot link or modify a SuperAdmin user." });
                }

                var alreadyLinked = await _dbContext.StaffMembers.AnyAsync(s => s.UserId == resolvedUserId);
                if (alreadyLinked)
                {
                    return Conflict(new { message = "This system user account is already linked to another staff profile." });
                }

                var targetUser = await _userManager.FindByIdAsync(resolvedUserId);
                if (targetUser is null)
                {
                    return NotFound(new { message = $"User account '{resolvedUserId}' was not found." });
                }

                targetUser.DepartmentId = deptId ?? targetUser.DepartmentId;
                targetUser.FullName = fullName;
                targetUser.PhoneNumber = dto.Phone.Trim();
                if (IsInactiveStaffStatus(dto.Status))
                {
                    targetUser.LockoutEnabled = true;
                    targetUser.LockoutEnd = DateTimeOffset.UtcNow.AddYears(100);
                }
                else
                {
                    targetUser.LockoutEnd = null;
                }
                await _userManager.UpdateAsync(targetUser);
                await AssignCanonicalPortalRoleAsync(targetUser, requestedRole, replaceExistingNonSuperAdmin: !string.IsNullOrWhiteSpace(dto.Role));
            }
            else if (dto.CreateUserAccount)
            {
                var existingUser = await _userManager.FindByEmailAsync(normalizedEmail);
                if (existingUser != null)
                {
                    if (caller?.IsSuperAdmin != true && await _userManager.IsInRoleAsync(existingUser, Roles.SuperAdmin))
                    {
                        return StatusCode(StatusCodes.Status403Forbidden, new { message = "Admin cannot link or modify a SuperAdmin user." });
                    }

                    var alreadyLinked = await _dbContext.StaffMembers.AnyAsync(s => s.UserId == existingUser.Id);
                    if (alreadyLinked)
                    {
                        return Conflict(new { message = $"User '{normalizedEmail}' is already linked to another staff member." });
                    }

                    existingUser.DepartmentId = deptId ?? existingUser.DepartmentId;
                    existingUser.FullName = fullName;
                    existingUser.PhoneNumber = dto.Phone.Trim();
                    if (IsInactiveStaffStatus(dto.Status))
                    {
                        existingUser.LockoutEnabled = true;
                        existingUser.LockoutEnd = DateTimeOffset.UtcNow.AddYears(100);
                    }
                    else
                    {
                        existingUser.LockoutEnd = null;
                    }
                    await _userManager.UpdateAsync(existingUser);
                    await AssignCanonicalPortalRoleAsync(existingUser, requestedRole, replaceExistingNonSuperAdmin: true);
                    resolvedUserId = existingUser.Id;
                }
                else
                {
                    var hasExplicitPassword = !string.IsNullOrWhiteSpace(dto.Password);
                    var initialPassword = hasExplicitPassword
                        ? dto.Password!.Trim()
                        : $"Velora#{Guid.NewGuid().ToString("N")[..8]}!";

                    if (!hasExplicitPassword)
                    {
                        temporaryPassword = initialPassword;
                    }

                    var appUser = new ApplicationUser
                    {
                        UserName = normalizedEmail,
                        Email = normalizedEmail,
                        FullName = fullName,
                        PhoneNumber = dto.Phone.Trim(),
                        EmailConfirmed = true,
                        DepartmentId = deptId,
                        CreatedAt = DateTime.UtcNow
                    };

                    if (IsInactiveStaffStatus(dto.Status))
                    {
                        appUser.LockoutEnabled = true;
                        appUser.LockoutEnd = DateTimeOffset.UtcNow.AddYears(100);
                    }

                    var userRes = await _userManager.CreateAsync(appUser, initialPassword);
                    if (!userRes.Succeeded)
                    {
                        return BadRequest(new
                        {
                            message = "Failed to create linked user account.",
                            errors = userRes.Errors.Select(e => e.Description)
                        });
                    }

                    await AssignCanonicalPortalRoleAsync(appUser, requestedRole, replaceExistingNonSuperAdmin: false);
                    resolvedUserId = appUser.Id;
                }
            }

            // Inherit BaseSalary and DefaultShift from Designation when omitted
            var salary = dto.Salary ?? designation?.BaseSalary;
            var resolvedShift = string.IsNullOrWhiteSpace(dto.Shift)
                ? (designation?.DefaultShift ?? "Morning (7:00 AM - 3:30 PM)")
                : dto.Shift.Trim();

            var staff = new StaffMember
            {
                StaffCode = staffCode,
                FirstName = firstName,
                LastName = lastName,
                Email = normalizedEmail,
                Phone = dto.Phone.Trim(),
                EmergencyContact = dto.EmergencyContact?.Trim(),
                EmergencyPhone = dto.EmergencyPhone?.Trim(),
                DepartmentId = deptId,
                DesignationId = desigId,
                EmploymentType = string.IsNullOrWhiteSpace(dto.EmploymentType) ? "Full-time" : dto.EmploymentType.Trim(),
                Status = string.IsNullOrWhiteSpace(dto.Status) ? "Active" : dto.Status.Trim(),
                HireDate = dto.HireDate ?? DateTime.UtcNow,
                LeavingDate = dto.LeavingDate,
                Shift = resolvedShift,
                Salary = salary,
                BonusAllowance = dto.BonusAllowance ?? 0m,
                Deductions = dto.Deductions ?? 0m,
                PaymentMethod = string.IsNullOrWhiteSpace(dto.PaymentMethod) ? "BankTransfer" : dto.PaymentMethod.Trim(),
                BankName = dto.BankName?.Trim(),
                BankAccountNumber = dto.BankAccountNumber?.Trim(),
                BankRoutingOrBranch = dto.BankRoutingOrBranch?.Trim(),
                NationalId = dto.NationalId?.Trim(),
                TaxId = dto.TaxId?.Trim(),
                Address = dto.Address?.Trim(),
                Notes = dto.Notes?.Trim(),
                UserId = resolvedUserId,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            _dbContext.StaffMembers.Add(staff);
            await _dbContext.SaveChangesAsync();

            await _auditService.LogAsync(
                action: "CreateStaff",
                category: "Staff",
                entityName: "StaffMember",
                entityId: staff.Id,
                details: $"Created staff member '{staff.FullName}' ({staff.StaffCode}) with portal access={(resolvedUserId != null)} role '{requestedRole}'",
                newValues: new { staff.StaffCode, staff.FullName, staff.Email, staff.DepartmentId, staff.DesignationId, staff.Status, HasPortalAccess = resolvedUserId != null, Role = requestedRole }
            );

            return CreatedAtAction(nameof(GetStaffById), new { id = staff.Id }, new
            {
                message = "Staff member created successfully.",
                id = staff.Id,
                staffCode = staff.StaffCode,
                userId = staff.UserId,
                temporaryPassword
            });
        }

        // PUT: api/staff/{id}
        [HttpPut("{id}")]
        [Authorize(Policy = "AdminOnly")]
        public async Task<IActionResult> UpdateStaff(string id, [FromBody] CreateOrUpdateStaffDto dto)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            var caller = await _pmsAccess.GetCallerContextAsync(User);
            var staff = await _dbContext.StaffMembers.FindAsync(id);
            if (staff == null)
            {
                return NotFound(new { message = $"Staff member with ID '{id}' was not found." });
            }

            if (caller?.IsSuperAdmin != true)
            {
                if (!string.IsNullOrWhiteSpace(staff.UserId) && await _pmsAccess.IsTargetProtectedSuperAdminAsync(staff.UserId))
                {
                    return StatusCode(StatusCodes.Status403Forbidden, new { message = "Admin accounts cannot edit SuperAdmin staff profiles." });
                }
                if (!string.IsNullOrWhiteSpace(dto.Role) && string.Equals(dto.Role.Trim(), Roles.SuperAdmin, StringComparison.OrdinalIgnoreCase))
                {
                    return StatusCode(StatusCodes.Status403Forbidden, new { message = "Only SuperAdmin can assign the SuperAdmin role." });
                }
            }

            var deptId = string.IsNullOrWhiteSpace(dto.DepartmentId) ? null : dto.DepartmentId.Trim();
            var desigId = string.IsNullOrWhiteSpace(dto.DesignationId) ? null : dto.DesignationId.Trim();

            Designation? designation = null;
            if (!string.IsNullOrWhiteSpace(desigId))
            {
                designation = await _dbContext.Designations.FindAsync(desigId);
                if (designation is null)
                {
                    return BadRequest(new { message = $"Selected designation '{desigId}' does not exist." });
                }

                if (string.IsNullOrWhiteSpace(deptId) && !string.IsNullOrWhiteSpace(designation.DepartmentId))
                {
                    deptId = designation.DepartmentId;
                }
                else if (!string.IsNullOrWhiteSpace(deptId) &&
                         !string.IsNullOrWhiteSpace(designation.DepartmentId) &&
                         !string.Equals(deptId, designation.DepartmentId, StringComparison.OrdinalIgnoreCase))
                {
                    return BadRequest(new { message = $"Designation '{designation.Title}' belongs to a different department than selected." });
                }
            }

            if (!string.IsNullOrWhiteSpace(deptId) && !await _dbContext.Departments.AnyAsync(d => d.Id == deptId))
            {
                return BadRequest(new { message = $"Selected department '{deptId}' does not exist." });
            }

            string? requestedRole = null;
            if (!string.IsNullOrWhiteSpace(dto.Role))
            {
                requestedRole = Roles.NormalizeCanonicalRole(dto.Role);
                if (requestedRole is null || !Roles.IsPmsRole(requestedRole))
                {
                    return BadRequest(new { message = $"Invalid staff portal role '{dto.Role}'." });
                }
            }

            if (!string.IsNullOrWhiteSpace(dto.StaffCode))
            {
                var newCode = dto.StaffCode.Trim().ToUpper();
                if (newCode != staff.StaffCode)
                {
                    var exists = await _dbContext.StaffMembers.AnyAsync(s => s.Id != id && s.StaffCode == newCode);
                    if (exists)
                    {
                        return Conflict(new { message = $"Staff code '{newCode}' is already taken." });
                    }
                    staff.StaffCode = newCode;
                }
            }

            var fullName = dto.FullName.Trim();
            if (string.IsNullOrWhiteSpace(fullName))
            {
                return BadRequest(new { message = "Staff full name is required." });
            }
            var (firstName, lastName) = NameHelper.SplitFullName(fullName);

            var oldValues = new { staff.StaffCode, staff.FullName, staff.Email, staff.DepartmentId, staff.DesignationId, staff.Status, staff.Shift, staff.Salary, staff.UserId };

            staff.FirstName = firstName;
            staff.LastName = lastName;
            staff.Email = dto.Email.Trim().ToLower();
            staff.Phone = dto.Phone.Trim();
            staff.EmergencyContact = dto.EmergencyContact?.Trim();
            staff.EmergencyPhone = dto.EmergencyPhone?.Trim();
            staff.DepartmentId = deptId;
            staff.DesignationId = desigId;
            staff.EmploymentType = string.IsNullOrWhiteSpace(dto.EmploymentType) ? staff.EmploymentType : dto.EmploymentType.Trim();
            staff.Status = string.IsNullOrWhiteSpace(dto.Status) ? staff.Status : dto.Status.Trim();
            if (dto.HireDate.HasValue) staff.HireDate = dto.HireDate.Value;
            staff.LeavingDate = dto.LeavingDate ?? (string.Equals(staff.Status, "Terminated", StringComparison.OrdinalIgnoreCase) ? DateTime.UtcNow : staff.LeavingDate);
            if (!string.IsNullOrWhiteSpace(dto.Shift)) staff.Shift = dto.Shift.Trim();
            staff.Salary = dto.Salary ?? staff.Salary ?? designation?.BaseSalary;
            if (dto.BonusAllowance.HasValue) staff.BonusAllowance = dto.BonusAllowance.Value;
            if (dto.Deductions.HasValue) staff.Deductions = dto.Deductions.Value;
            if (!string.IsNullOrWhiteSpace(dto.PaymentMethod)) staff.PaymentMethod = dto.PaymentMethod.Trim();
            staff.BankName = dto.BankName?.Trim() ?? staff.BankName;
            staff.BankAccountNumber = dto.BankAccountNumber?.Trim() ?? staff.BankAccountNumber;
            staff.BankRoutingOrBranch = dto.BankRoutingOrBranch?.Trim() ?? staff.BankRoutingOrBranch;
            staff.NationalId = dto.NationalId?.Trim() ?? staff.NationalId;
            staff.TaxId = dto.TaxId?.Trim() ?? staff.TaxId;
            staff.Address = dto.Address?.Trim();
            staff.Notes = dto.Notes?.Trim();

            string? temporaryPassword = null;

            if (dto.UnlinkUser)
            {
                staff.UserId = null;
            }
            else if (!string.IsNullOrWhiteSpace(dto.UserId))
            {
                var targetUid = dto.UserId.Trim();
                if (caller?.IsSuperAdmin != true && await _pmsAccess.IsTargetProtectedSuperAdminAsync(targetUid))
                {
                    return StatusCode(StatusCodes.Status403Forbidden, new { message = "Admin accounts cannot link SuperAdmin accounts." });
                }
                var conflict = await _dbContext.StaffMembers.AnyAsync(s => s.Id != id && s.UserId == targetUid);
                if (conflict)
                {
                    return Conflict(new { message = "Target user account is already linked to another staff member." });
                }
                staff.UserId = targetUid;
            }
            else if (string.IsNullOrWhiteSpace(staff.UserId) && dto.CreateUserAccount && !string.IsNullOrWhiteSpace(requestedRole))
            {
                var existingUser = await _userManager.FindByEmailAsync(staff.Email);
                if (existingUser != null)
                {
                    if (caller?.IsSuperAdmin != true && await _userManager.IsInRoleAsync(existingUser, Roles.SuperAdmin))
                    {
                        return StatusCode(StatusCodes.Status403Forbidden, new { message = "Admin accounts cannot link SuperAdmin accounts." });
                    }
                    var conflict = await _dbContext.StaffMembers.AnyAsync(s => s.Id != id && s.UserId == existingUser.Id);
                    if (conflict)
                    {
                        return Conflict(new { message = $"User '{staff.Email}' is already linked to another staff member." });
                    }
                    staff.UserId = existingUser.Id;
                }
                else
                {
                    var hasExplicitPassword = !string.IsNullOrWhiteSpace(dto.Password);
                    var initialPassword = hasExplicitPassword ? dto.Password!.Trim() : $"Velora#{Guid.NewGuid().ToString("N")[..8]}!";
                    if (!hasExplicitPassword) temporaryPassword = initialPassword;

                    var newUser = new ApplicationUser
                    {
                        UserName = staff.Email,
                        Email = staff.Email,
                        FullName = staff.FullName,
                        PhoneNumber = staff.Phone,
                        EmailConfirmed = true,
                        DepartmentId = staff.DepartmentId,
                        CreatedAt = DateTime.UtcNow
                    };
                    var createRes = await _userManager.CreateAsync(newUser, initialPassword);
                    if (!createRes.Succeeded)
                    {
                        return BadRequest(new { message = "Failed to provision linked user account.", errors = createRes.Errors.Select(e => e.Description) });
                    }
                    staff.UserId = newUser.Id;
                }
            }

            staff.UpdatedAt = DateTime.UtcNow;

            var headedDepartments = await _dbContext.Departments
                .Where(d => d.HeadStaffId == staff.Id)
                .ToListAsync();
            foreach (var d in headedDepartments)
            {
                d.HeadOfDepartment = staff.FullName;
            }

            if (!string.IsNullOrWhiteSpace(staff.UserId))
            {
                var linkedUser = await _userManager.FindByIdAsync(staff.UserId);
                if (linkedUser != null)
                {
                    if (!string.Equals(linkedUser.Email, staff.Email, StringComparison.OrdinalIgnoreCase))
                    {
                        var emailOwner = await _userManager.FindByEmailAsync(staff.Email);
                        if (emailOwner != null && emailOwner.Id != linkedUser.Id)
                        {
                            return Conflict(new { message = $"Email '{staff.Email}' is already used by another portal account." });
                        }
                        linkedUser.Email = staff.Email;
                        linkedUser.UserName = staff.Email;
                    }

                    linkedUser.FullName = staff.FullName;
                    linkedUser.PhoneNumber = staff.Phone;
                    linkedUser.DepartmentId = staff.DepartmentId;

                    if (IsInactiveStaffStatus(staff.Status))
                    {
                        linkedUser.LockoutEnabled = true;
                        linkedUser.LockoutEnd = DateTimeOffset.UtcNow.AddYears(100);
                    }
                    else
                    {
                        linkedUser.LockoutEnd = null;
                    }

                    var userUpdate = await _userManager.UpdateAsync(linkedUser);
                    if (!userUpdate.Succeeded)
                    {
                        return BadRequest(new { message = "Failed to sync linked user account.", errors = userUpdate.Errors.Select(e => e.Description) });
                    }

                    if (!string.IsNullOrWhiteSpace(requestedRole))
                    {
                        await AssignCanonicalPortalRoleAsync(linkedUser, requestedRole, replaceExistingNonSuperAdmin: true);
                    }
                }
            }

            await SyncDepartmentHeadNameAsync(staff);
            await _dbContext.SaveChangesAsync();

            await _auditService.LogAsync(
                action: "UpdateStaff",
                category: "Staff",
                entityName: "StaffMember",
                entityId: id,
                details: $"Updated staff member '{staff.FullName}' ({staff.StaffCode})",
                oldValues: oldValues,
                newValues: new { staff.StaffCode, staff.FullName, staff.Email, staff.DepartmentId, staff.DesignationId, staff.Status, staff.Shift, staff.Salary, staff.UserId, Role = requestedRole }
            );

            return Ok(new { message = "Staff member updated successfully.", userId = staff.UserId, temporaryPassword });
        }

        // DELETE: api/staff/{id}
        [HttpDelete("{id}")]
        [Authorize(Policy = "AdminOnly")]
        public async Task<IActionResult> DeleteStaff(string id)
        {
            var caller = await _pmsAccess.GetCallerContextAsync(User);
            var staff = await _dbContext.StaffMembers.FindAsync(id);
            if (staff == null)
            {
                return NotFound(new { message = $"Staff member with ID '{id}' was not found." });
            }

            if (caller?.IsSuperAdmin != true && !string.IsNullOrWhiteSpace(staff.UserId) &&
                await _pmsAccess.IsTargetProtectedSuperAdminAsync(staff.UserId))
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { message = "Admin accounts cannot delete SuperAdmin staff profiles." });
            }

            // Clear department head pointer if assigned
            var headedDepts = await _dbContext.Departments.Where(d => d.HeadStaffId == id).ToListAsync();
            foreach (var d in headedDepts)
            {
                d.HeadStaffId = null;
                d.HeadOfDepartment = null;
                d.UpdatedAt = DateTime.UtcNow;
            }

            // Disable linked portal access cleanly (preserve audit trail safety while preventing orphaned logins)
            if (!string.IsNullOrWhiteSpace(staff.UserId))
            {
                var linkedUser = await _userManager.FindByIdAsync(staff.UserId);
                if (linkedUser != null && !await _userManager.IsInRoleAsync(linkedUser, Roles.SuperAdmin))
                {
                    linkedUser.LockoutEnabled = true;
                    linkedUser.LockoutEnd = DateTimeOffset.UtcNow.AddYears(100);
                    linkedUser.DepartmentId = null;
                    await _userManager.UpdateAsync(linkedUser);

                    var currentRoles = await _userManager.GetRolesAsync(linkedUser);
                    var pmsRoles = currentRoles.Where(Roles.IsPmsRole).ToList();
                    if (pmsRoles.Count > 0)
                    {
                        await _userManager.RemoveFromRolesAsync(linkedUser, pmsRoles);
                    }
                    if (!await _userManager.IsInRoleAsync(linkedUser, Roles.Guest))
                    {
                        await _userManager.AddToRoleAsync(linkedUser, Roles.Guest);
                    }
                }
            }

            _dbContext.StaffMembers.Remove(staff);
            await _dbContext.SaveChangesAsync();

            await _auditService.LogAsync(
                action: "DeleteStaff",
                category: "Staff",
                entityName: "StaffMember",
                entityId: id,
                details: $"Deleted staff member '{staff.FullName}' ({staff.StaffCode})",
                oldValues: new { staff.StaffCode, staff.FullName, staff.Email, staff.UserId }
            );

            return Ok(new { message = $"Staff member '{staff.FullName}' deleted successfully." });
        }

        // PATCH: api/staff/{id}/status
        [HttpPatch("{id}/status")]
        [Authorize(Policy = "AdminOnly")]
        public async Task<IActionResult> UpdateStatus(string id, [FromBody] UpdateStaffStatusDto dto)
        {
            var caller = await _pmsAccess.GetCallerContextAsync(User);
            var staff = await _dbContext.StaffMembers.FindAsync(id);
            if (staff == null)
            {
                return NotFound(new { message = $"Staff member with ID '{id}' was not found." });
            }

            if (caller?.IsSuperAdmin != true && !string.IsNullOrWhiteSpace(staff.UserId) &&
                await _pmsAccess.IsTargetProtectedSuperAdminAsync(staff.UserId))
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { message = "Admin accounts cannot change SuperAdmin status." });
            }

            var oldStatus = staff.Status;
            staff.Status = dto.Status.Trim();
            if (string.Equals(staff.Status, "Terminated", StringComparison.OrdinalIgnoreCase))
            {
                staff.LeavingDate ??= DateTime.UtcNow;
            }
            staff.UpdatedAt = DateTime.UtcNow;

            var headedDepartments = await _dbContext.Departments
                .Where(d => d.HeadStaffId == staff.Id)
                .ToListAsync();
            foreach (var d in headedDepartments)
            {
                d.HeadOfDepartment = staff.FullName;
            }

            if (!string.IsNullOrWhiteSpace(staff.UserId))
            {
                var linkedUser = await _userManager.FindByIdAsync(staff.UserId);
                if (linkedUser != null)
                {
                    if (IsInactiveStaffStatus(staff.Status))
                    {
                        linkedUser.LockoutEnabled = true;
                        linkedUser.LockoutEnd = DateTimeOffset.UtcNow.AddYears(100);
                    }
                    else
                    {
                        linkedUser.LockoutEnd = null;
                    }
                    await _userManager.UpdateAsync(linkedUser);
                }
            }

            await _dbContext.SaveChangesAsync();

            await _auditService.LogAsync(
                action: "UpdateStaffStatus",
                category: "Staff",
                entityName: "StaffMember",
                entityId: id,
                details: $"Updated employment status for '{staff.FullName}' from {oldStatus} to {staff.Status}",
                oldValues: new { Status = oldStatus },
                newValues: new { Status = staff.Status }
            );

            return Ok(new { message = $"Employment status updated to '{staff.Status}'.", status = staff.Status });
        }

        // PATCH: api/staff/{id}/shift
        [HttpPatch("{id}/shift")]
        [Authorize(Policy = "AdminOnly")]
        public async Task<IActionResult> UpdateShift(string id, [FromBody] UpdateStaffShiftDto dto)
        {
            var caller = await _pmsAccess.GetCallerContextAsync(User);
            var staff = await _dbContext.StaffMembers.FindAsync(id);
            if (staff == null)
            {
                return NotFound(new { message = $"Staff member with ID '{id}' was not found." });
            }

            if (caller?.IsSuperAdmin != true && !string.IsNullOrWhiteSpace(staff.UserId) &&
                await _pmsAccess.IsTargetProtectedSuperAdminAsync(staff.UserId))
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { message = "Admin accounts cannot modify SuperAdmin staff shifts." });
            }

            var oldShift = staff.Shift;
            staff.Shift = dto.Shift.Trim();
            staff.UpdatedAt = DateTime.UtcNow;

            var headedDepartments = await _dbContext.Departments
                .Where(d => d.HeadStaffId == staff.Id)
                .ToListAsync();
            foreach (var d in headedDepartments)
            {
                d.HeadOfDepartment = staff.FullName;
            }
            await _dbContext.SaveChangesAsync();

            await _auditService.LogAsync(
                action: "UpdateStaffShift",
                category: "Staff",
                entityName: "StaffMember",
                entityId: id,
                details: $"Updated shift assignment for '{staff.FullName}' to '{staff.Shift}'",
                oldValues: new { Shift = oldShift },
                newValues: new { Shift = staff.Shift }
            );

            return Ok(new { message = $"Shift assignment updated to '{staff.Shift}'.", shift = staff.Shift });
        }

        // POST: api/staff/{id}/link-user
        [HttpPost("{id}/link-user")]
        [Authorize(Policy = "AdminOnly")]
        public async Task<IActionResult> LinkUser(string id, [FromBody] LinkStaffUserDto? dto)
        {
            var caller = await _pmsAccess.GetCallerContextAsync(User);
            var staff = await _dbContext.StaffMembers
                .Include(s => s.Designation)
                .FirstOrDefaultAsync(s => s.Id == id);
            if (staff == null)
            {
                return NotFound(new { message = $"Staff member with ID '{id}' was not found." });
            }

            if (caller?.IsSuperAdmin != true && !string.IsNullOrWhiteSpace(staff.UserId) &&
                await _pmsAccess.IsTargetProtectedSuperAdminAsync(staff.UserId))
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { message = "Admin accounts cannot unlink SuperAdmin accounts." });
            }

            var oldUserId = staff.UserId;
            var userId = dto?.UserId?.Trim();

            if (!string.IsNullOrWhiteSpace(userId))
            {
                if (caller?.IsSuperAdmin != true && await _pmsAccess.IsTargetProtectedSuperAdminAsync(userId))
                {
                    return StatusCode(StatusCodes.Status403Forbidden, new { message = "Admin accounts cannot link SuperAdmin accounts." });
                }

                var alreadyLinked = await _dbContext.StaffMembers.AnyAsync(s => s.Id != id && s.UserId == userId);
                if (alreadyLinked)
                {
                    return Conflict(new { message = "This system user account is already linked to another staff member." });
                }

                var user = await _userManager.FindByIdAsync(userId);
                if (user == null)
                {
                    return NotFound(new { message = $"User account with ID '{userId}' was not found." });
                }

                staff.UserId = user.Id;
                user.DepartmentId = staff.DepartmentId ?? user.DepartmentId;
                if (IsInactiveStaffStatus(staff.Status))
                {
                    user.LockoutEnabled = true;
                    user.LockoutEnd = DateTimeOffset.UtcNow.AddYears(100);
                }
                else
                {
                    user.LockoutEnd = null;
                }
                await _userManager.UpdateAsync(user);

                var currentRoles = await _userManager.GetRolesAsync(user);
                if (currentRoles.Count == 0 || currentRoles.All(r => string.Equals(r, Roles.Guest, StringComparison.OrdinalIgnoreCase)))
                {
                    var suggestedRole = Roles.NormalizeCanonicalRole(staff.Designation?.DefaultRole) ?? Roles.Staff;
                    if (!string.Equals(suggestedRole, Roles.SuperAdmin, StringComparison.OrdinalIgnoreCase) || caller?.IsSuperAdmin == true)
                    {
                        await AssignCanonicalPortalRoleAsync(user, suggestedRole, replaceExistingNonSuperAdmin: false);
                    }
                }
            }
            else
            {
                staff.UserId = null;
            }

            staff.UpdatedAt = DateTime.UtcNow;

            var headedDepartments = await _dbContext.Departments
                .Where(d => d.HeadStaffId == staff.Id)
                .ToListAsync();
            foreach (var d in headedDepartments)
            {
                d.HeadOfDepartment = staff.FullName;
            }
            await _dbContext.SaveChangesAsync();

            await _auditService.LogAsync(
                action: "LinkStaffUser",
                category: "Staff",
                entityName: "StaffMember",
                entityId: id,
                details: $"Updated user account link for '{staff.FullName}'",
                oldValues: new { UserId = oldUserId },
                newValues: new { UserId = staff.UserId }
            );

            return Ok(new { message = "User linkage updated successfully.", userId = staff.UserId });
        }
    }
}
