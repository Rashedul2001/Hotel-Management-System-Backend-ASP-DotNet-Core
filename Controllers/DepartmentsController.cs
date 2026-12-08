using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.DTOs.Department;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Entities.Authorization;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Controllers
{
    [Route("api/departments")]
    [ApiController]
    [Authorize(Policy = "StaffAccess")]
    public class DepartmentsController(
        ApplicationDbContext dbContext,
        IPmsAccessService pmsAccess,
        IAuditService auditService) : ControllerBase
    {
        private readonly ApplicationDbContext _dbContext = dbContext;
        private readonly IPmsAccessService _pmsAccess = pmsAccess;
        private readonly IAuditService _auditService = auditService;

        private async Task<(string? HeadStaffId, string? HeadName, IActionResult? Error)> ResolveDepartmentHeadAsync(
            string? requestedHeadStaffId,
            string? requestedHeadName)
        {
            if (string.IsNullOrWhiteSpace(requestedHeadStaffId))
            {
                return (null, string.IsNullOrWhiteSpace(requestedHeadName) ? null : requestedHeadName.Trim(), null);
            }

            var staff = await _dbContext.StaffMembers
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == requestedHeadStaffId.Trim());

            if (staff is null)
            {
                return (null, null, BadRequest(new { message = $"Selected head of department staff member '{requestedHeadStaffId}' was not found." }));
            }

            return (staff.Id, staff.FullName, null);
        }

        // GET: api/departments
        [HttpGet]
        public async Task<IActionResult> GetDepartments()
        {
            var departments = await _dbContext.Departments
                .Include(d => d.StaffMembers)
                .Include(d => d.Designations)
                .Include(d => d.HeadStaff)
                .OrderBy(d => d.Name)
                .Select(d => new DepartmentDto
                {
                    Id = d.Id,
                    Name = d.Name,
                    Code = d.Code,
                    ScopeKey = string.IsNullOrWhiteSpace(d.ScopeKey) ? DepartmentScopes.General : d.ScopeKey,
                    Description = d.Description,
                    HeadStaffId = d.HeadStaffId,
                    HeadOfDepartment = d.HeadStaff != null ? (d.HeadStaff.FirstName + " " + d.HeadStaff.LastName).Trim() : d.HeadOfDepartment,
                    Email = d.Email,
                    Phone = d.Phone,
                    Location = d.Location,
                    Budget = d.Budget,
                    IsActive = d.IsActive,
                    StaffCount = d.StaffMembers.Count,
                    DesignationsCount = d.Designations.Count,
                    CreatedAt = d.CreatedAt,
                    UpdatedAt = d.UpdatedAt
                })
                .ToListAsync();

            return Ok(departments);
        }

        // GET: api/departments/{id}
        [HttpGet("{id}")]
        public async Task<IActionResult> GetDepartmentById(string id)
        {
            var dept = await _dbContext.Departments
                .Include(d => d.HeadStaff)
                .Include(d => d.StaffMembers)
                    .ThenInclude(s => s.Designation)
                .Include(d => d.Designations)
                .FirstOrDefaultAsync(d => d.Id == id);

            if (dept == null)
            {
                return NotFound(new { message = $"Department with ID '{id}' was not found." });
            }

            return Ok(new
            {
                dept.Id,
                dept.Name,
                dept.Code,
                dept.ScopeKey,
                dept.Description,
                dept.HeadStaffId,
                HeadOfDepartment = dept.HeadStaff != null ? dept.HeadStaff.FullName : dept.HeadOfDepartment,
                dept.Email,
                dept.Phone,
                dept.Location,
                dept.Budget,
                dept.IsActive,
                dept.CreatedAt,
                dept.UpdatedAt,
                StaffMembers = dept.StaffMembers.Select(s => new
                {
                    s.Id,
                    s.StaffCode,
                    s.FullName,
                    s.Email,
                    s.Phone,
                    DesignationTitle = s.Designation?.Title,
                    s.EmploymentType,
                    s.Status,
                    s.Shift
                }),
                Designations = dept.Designations.Select(dg => new
                {
                    dg.Id,
                    dg.Title,
                    dg.Level,
                    dg.DefaultRole,
                    dg.DefaultShift,
                    dg.IsActive,
                    dg.BaseSalary
                })
            });
        }

        // POST: api/departments
        [HttpPost]
        [Authorize(Policy = "AdminOnly")]
        public async Task<IActionResult> CreateDepartment([FromBody] CreateOrUpdateDepartmentDto dto)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            var codeUpper = dto.Code.Trim().ToUpper();
            var codeExists = await _dbContext.Departments.AnyAsync(d => d.Code.ToUpper() == codeUpper);
            if (codeExists)
            {
                return Conflict(new { message = $"Department code '{dto.Code}' already exists." });
            }

            var (headStaffId, headName, headErr) = await ResolveDepartmentHeadAsync(dto.HeadStaffId, dto.HeadOfDepartment);
            if (headErr != null) return headErr;

            var scopeKey = !string.IsNullOrWhiteSpace(dto.ScopeKey)
                ? DepartmentScopes.Normalize(dto.ScopeKey)
                : DepartmentScopes.Normalize(dto.Name);

            var dept = new Department
            {
                Name = dto.Name.Trim(),
                Code = codeUpper,
                ScopeKey = scopeKey,
                Description = dto.Description?.Trim(),
                HeadStaffId = headStaffId,
                HeadOfDepartment = headName,
                Email = dto.Email?.Trim(),
                Phone = dto.Phone?.Trim(),
                Location = dto.Location?.Trim(),
                Budget = dto.Budget,
                IsActive = dto.IsActive,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            _dbContext.Departments.Add(dept);
            await _dbContext.SaveChangesAsync();

            await _auditService.LogAsync(
                action: "CreateDepartment",
                category: "Departments",
                entityName: "Department",
                entityId: dept.Id,
                details: $"Created department '{dept.Name}' ({dept.Code}, Scope: {dept.ScopeKey})",
                newValues: new { dept.Name, dept.Code, dept.ScopeKey, dept.Budget, dept.HeadStaffId, dept.HeadOfDepartment, dept.IsActive }
            );

            return CreatedAtAction(nameof(GetDepartmentById), new { id = dept.Id }, new DepartmentDto
            {
                Id = dept.Id,
                Name = dept.Name,
                Code = dept.Code,
                ScopeKey = dept.ScopeKey,
                Description = dept.Description,
                HeadStaffId = dept.HeadStaffId,
                HeadOfDepartment = dept.HeadOfDepartment,
                Email = dept.Email,
                Phone = dept.Phone,
                Location = dept.Location,
                Budget = dept.Budget,
                IsActive = dept.IsActive,
                StaffCount = 0,
                DesignationsCount = 0,
                CreatedAt = dept.CreatedAt,
                UpdatedAt = dept.UpdatedAt
            });
        }

        // PUT: api/departments/{id}
        [HttpPut("{id}")]
        [Authorize(Policy = "AdminOnly")]
        public async Task<IActionResult> UpdateDepartment(string id, [FromBody] CreateOrUpdateDepartmentDto dto)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            var dept = await _dbContext.Departments.FindAsync(id);
            if (dept == null)
            {
                return NotFound(new { message = $"Department with ID '{id}' was not found." });
            }

            var codeUpper = dto.Code.Trim().ToUpper();
            var codeConflict = await _dbContext.Departments
                .AnyAsync(d => d.Id != id && d.Code.ToUpper() == codeUpper);
            if (codeConflict)
            {
                return Conflict(new { message = $"Department code '{dto.Code}' is already in use by another department." });
            }

            var (headStaffId, headName, headErr) = await ResolveDepartmentHeadAsync(dto.HeadStaffId, dto.HeadOfDepartment);
            if (headErr != null) return headErr;

            var oldValues = new { dept.Name, dept.Code, dept.ScopeKey, dept.Budget, dept.HeadStaffId, dept.HeadOfDepartment, dept.IsActive };

            dept.Name = dto.Name.Trim();
            dept.Code = codeUpper;
            dept.ScopeKey = !string.IsNullOrWhiteSpace(dto.ScopeKey)
                ? DepartmentScopes.Normalize(dto.ScopeKey)
                : DepartmentScopes.Normalize(dto.Name);
            dept.Description = dto.Description?.Trim();
            dept.HeadStaffId = headStaffId;
            dept.HeadOfDepartment = headName;
            dept.Email = dto.Email?.Trim();
            dept.Phone = dto.Phone?.Trim();
            dept.Location = dto.Location?.Trim();
            dept.Budget = dto.Budget;
            dept.IsActive = dto.IsActive;
            dept.UpdatedAt = DateTime.UtcNow;

            await _dbContext.SaveChangesAsync();

            await _auditService.LogAsync(
                action: "UpdateDepartment",
                category: "Departments",
                entityName: "Department",
                entityId: dept.Id,
                details: $"Updated department '{dept.Name}' ({dept.Code}, Scope: {dept.ScopeKey})",
                oldValues: oldValues,
                newValues: new { dept.Name, dept.Code, dept.ScopeKey, dept.Budget, dept.HeadStaffId, dept.HeadOfDepartment, dept.IsActive }
            );

            return Ok(new { message = "Department updated successfully." });
        }

        // DELETE: api/departments/{id}
        [HttpDelete("{id}")]
        [Authorize(Policy = "AdminOnly")]
        public async Task<IActionResult> DeleteDepartment(string id)
        {
            var dept = await _dbContext.Departments
                .Include(d => d.StaffMembers)
                .FirstOrDefaultAsync(d => d.Id == id);

            if (dept == null)
            {
                return NotFound(new { message = $"Department with ID '{id}' was not found." });
            }

            // Remove foreign keys safely
            await _dbContext.StaffMembers
                .Where(s => s.DepartmentId == id)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.DepartmentId, (string?)null));

            await _dbContext.Designations
                .Where(dg => dg.DepartmentId == id)
                .ExecuteUpdateAsync(dg => dg.SetProperty(x => x.DepartmentId, (string?)null));

            await _dbContext.Users
                .Where(u => u.DepartmentId == id)
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.DepartmentId, (string?)null));

            _dbContext.Departments.Remove(dept);
            await _dbContext.SaveChangesAsync();

            await _auditService.LogAsync(
                action: "DeleteDepartment",
                category: "Departments",
                entityName: "Department",
                entityId: id,
                details: $"Deleted department '{dept.Name}' ({dept.Code})",
                oldValues: new { dept.Name, dept.Code }
            );

            return Ok(new { message = $"Department '{dept.Name}' deleted successfully." });
        }

        // -------------------------------------------------------------
        // DESIGNATIONS (Job Titles)
        // -------------------------------------------------------------

        // GET: api/departments/designations
        [HttpGet("designations")]
        public async Task<IActionResult> GetDesignations([FromQuery] string? departmentId, [FromQuery] bool activeOnly = false)
        {
            var query = _dbContext.Designations
                .Include(dg => dg.Department)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(departmentId))
            {
                query = query.Where(dg => dg.DepartmentId == departmentId);
            }

            if (activeOnly)
            {
                query = query.Where(dg => dg.IsActive);
            }

            var designations = await query
                .OrderBy(dg => dg.Title)
                .Select(dg => new DesignationDto
                {
                    Id = dg.Id,
                    Title = dg.Title,
                    DepartmentId = dg.DepartmentId,
                    DepartmentName = dg.Department != null ? dg.Department.Name : null,
                    DepartmentCode = dg.Department != null ? dg.Department.Code : null,
                    DepartmentScope = dg.Department != null ? dg.Department.ScopeKey : null,
                    Level = dg.Level,
                    DefaultRole = string.IsNullOrWhiteSpace(dg.DefaultRole) ? Roles.Staff : dg.DefaultRole,
                    DefaultShift = dg.DefaultShift,
                    IsActive = dg.IsActive,
                    Description = dg.Description,
                    BaseSalary = dg.BaseSalary,
                    StaffCount = _dbContext.StaffMembers.Count(s => s.DesignationId == dg.Id),
                    CreatedAt = dg.CreatedAt
                })
                .ToListAsync();

            return Ok(designations);
        }

        // POST: api/departments/designations
        [HttpPost("designations")]
        [Authorize(Policy = "AdminOnly")]
        public async Task<IActionResult> CreateDesignation([FromBody] CreateOrUpdateDesignationDto dto)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            var caller = await _pmsAccess.GetCallerContextAsync(User);
            var deptId = string.IsNullOrWhiteSpace(dto.DepartmentId) ? null : dto.DepartmentId.Trim();
            if (!string.IsNullOrWhiteSpace(deptId) && !await _dbContext.Departments.AnyAsync(d => d.Id == deptId))
            {
                return BadRequest(new { message = $"Department '{deptId}' does not exist." });
            }

            var defaultRole = string.IsNullOrWhiteSpace(dto.DefaultRole)
                ? Roles.Staff
                : Roles.NormalizeCanonicalRole(dto.DefaultRole);

            if (defaultRole is null || !Roles.IsPmsRole(defaultRole))
            {
                return BadRequest(new { message = "DefaultRole must be one of the canonical PMS staff or manager roles." });
            }

            if (string.Equals(defaultRole, Roles.SuperAdmin, StringComparison.OrdinalIgnoreCase) && caller?.IsSuperAdmin != true)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { message = "Only SuperAdmin can configure a designation with the SuperAdmin default role." });
            }

            var designation = new Designation
            {
                Title = dto.Title.Trim(),
                DepartmentId = deptId,
                Level = dto.Level?.Trim(),
                DefaultRole = defaultRole,
                DefaultShift = string.IsNullOrWhiteSpace(dto.DefaultShift) ? null : dto.DefaultShift.Trim(),
                IsActive = dto.IsActive,
                Description = dto.Description?.Trim(),
                BaseSalary = dto.BaseSalary,
                CreatedAt = DateTime.UtcNow
            };

            _dbContext.Designations.Add(designation);
            await _dbContext.SaveChangesAsync();

            await _auditService.LogAsync(
                action: "CreateDesignation",
                category: "Departments",
                entityName: "Designation",
                entityId: designation.Id,
                details: $"Created designation '{designation.Title}' (DefaultRole: {designation.DefaultRole}, Base Salary: ৳{designation.BaseSalary})",
                newValues: new { designation.Title, designation.DepartmentId, designation.Level, designation.DefaultRole, designation.DefaultShift, designation.IsActive, designation.BaseSalary }
            );

            return Ok(new { message = "Designation created successfully.", id = designation.Id });
        }

        // PUT: api/departments/designations/{id}
        [HttpPut("designations/{id}")]
        [Authorize(Policy = "AdminOnly")]
        public async Task<IActionResult> UpdateDesignation(string id, [FromBody] CreateOrUpdateDesignationDto dto)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            var designation = await _dbContext.Designations.FindAsync(id);
            if (designation == null)
            {
                return NotFound(new { message = $"Designation with ID '{id}' was not found." });
            }

            var caller = await _pmsAccess.GetCallerContextAsync(User);
            var deptId = string.IsNullOrWhiteSpace(dto.DepartmentId) ? null : dto.DepartmentId.Trim();
            if (!string.IsNullOrWhiteSpace(deptId) && !await _dbContext.Departments.AnyAsync(d => d.Id == deptId))
            {
                return BadRequest(new { message = $"Department '{deptId}' does not exist." });
            }

            var defaultRole = string.IsNullOrWhiteSpace(dto.DefaultRole)
                ? Roles.Staff
                : Roles.NormalizeCanonicalRole(dto.DefaultRole);

            if (defaultRole is null || !Roles.IsPmsRole(defaultRole))
            {
                return BadRequest(new { message = "DefaultRole must be one of the canonical PMS staff or manager roles." });
            }

            if (string.Equals(defaultRole, Roles.SuperAdmin, StringComparison.OrdinalIgnoreCase) && caller?.IsSuperAdmin != true)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { message = "Only SuperAdmin can configure a designation with the SuperAdmin default role." });
            }

            var oldValues = new { designation.Title, designation.DepartmentId, designation.Level, designation.DefaultRole, designation.DefaultShift, designation.IsActive, designation.BaseSalary };

            designation.Title = dto.Title.Trim();
            designation.DepartmentId = deptId;
            designation.Level = dto.Level?.Trim();
            designation.DefaultRole = defaultRole;
            designation.DefaultShift = string.IsNullOrWhiteSpace(dto.DefaultShift) ? null : dto.DefaultShift.Trim();
            designation.IsActive = dto.IsActive;
            designation.Description = dto.Description?.Trim();
            designation.BaseSalary = dto.BaseSalary;

            await _dbContext.SaveChangesAsync();

            await _auditService.LogAsync(
                action: "UpdateDesignation",
                category: "Departments",
                entityName: "Designation",
                entityId: id,
                details: $"Updated designation '{designation.Title}' (DefaultRole: {designation.DefaultRole})",
                oldValues: oldValues,
                newValues: new { designation.Title, designation.DepartmentId, designation.Level, designation.DefaultRole, designation.DefaultShift, designation.IsActive, designation.BaseSalary }
            );

            return Ok(new { message = "Designation updated successfully." });
        }

        // DELETE: api/departments/designations/{id}
        [HttpDelete("designations/{id}")]
        [Authorize(Policy = "AdminOnly")]
        public async Task<IActionResult> DeleteDesignation(string id)
        {
            var designation = await _dbContext.Designations.FindAsync(id);
            if (designation == null)
            {
                return NotFound(new { message = $"Designation with ID '{id}' was not found." });
            }

            // Unlink staff members
            await _dbContext.StaffMembers
                .Where(s => s.DesignationId == id)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.DesignationId, (string?)null));

            _dbContext.Designations.Remove(designation);
            await _dbContext.SaveChangesAsync();

            await _auditService.LogAsync(
                action: "DeleteDesignation",
                category: "Departments",
                entityName: "Designation",
                entityId: id,
                details: $"Deleted designation '{designation.Title}'",
                oldValues: new { designation.Title, designation.DepartmentId }
            );

            return Ok(new { message = "Designation deleted successfully." });
        }
    }
}
