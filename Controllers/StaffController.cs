using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.DTOs.Staff;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Controllers
{
    [Route("api/staff")]
    [ApiController]
    [Authorize(Policy = "StaffAccess")]
    public class StaffController(ApplicationDbContext dbContext, IAuditService auditService) : ControllerBase
    {
        private readonly ApplicationDbContext _dbContext = dbContext;
        private readonly IAuditService _auditService = auditService;

        // GET: api/staff
        [HttpGet]
        public async Task<IActionResult> GetStaff(
            [FromQuery] string? search,
            [FromQuery] string? departmentId,
            [FromQuery] string? status,
            [FromQuery] string? employmentType,
            [FromQuery] string? shift,
            [FromQuery] int page = 1,
            [FromQuery] int limit = 50)
        {
            var query = _dbContext.StaffMembers
                .Include(s => s.Department)
                .Include(s => s.Designation)
                .Include(s => s.User)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                query = query.Where(s =>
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

            var totalCount = await query.CountAsync();

            var staffList = await query
                .OrderBy(s => s.StaffCode)
                .Skip((page - 1) * limit)
                .Take(limit)
                .Select(s => new StaffMemberDto
                {
                    Id = s.Id,
                    StaffCode = s.StaffCode,
                    FirstName = s.FirstName,
                    LastName = s.LastName,
                    FullName = s.FirstName + " " + s.LastName,
                    Email = s.Email,
                    Phone = s.Phone,
                    EmergencyContact = s.EmergencyContact,
                    EmergencyPhone = s.EmergencyPhone,
                    DepartmentId = s.DepartmentId,
                    DepartmentName = s.Department != null ? s.Department.Name : null,
                    DepartmentCode = s.Department != null ? s.Department.Code : null,
                    DesignationId = s.DesignationId,
                    DesignationTitle = s.Designation != null ? s.Designation.Title : null,
                    EmploymentType = s.EmploymentType,
                    Status = s.Status,
                    HireDate = s.HireDate,
                    Shift = s.Shift,
                    Salary = s.Salary,
                    Address = s.Address,
                    Notes = s.Notes,
                    UserId = s.UserId,
                    UserEmail = s.User != null ? s.User.Email : null,
                    CreatedAt = s.CreatedAt,
                    UpdatedAt = s.UpdatedAt
                })
                .ToListAsync();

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
        public async Task<IActionResult> GetStaffSummary()
        {
            var staff = await _dbContext.StaffMembers
                .Include(s => s.Department)
                .ToListAsync();

            var totalStaff = staff.Count;
            var activeStaff = staff.Count(s => s.Status.Equals("Active", StringComparison.OrdinalIgnoreCase));
            var onLeaveStaff = staff.Count(s => s.Status.Equals("On Leave", StringComparison.OrdinalIgnoreCase));
            var probationStaff = staff.Count(s => s.Status.Equals("Probation", StringComparison.OrdinalIgnoreCase));
            var totalDepartments = await _dbContext.Departments.CountAsync();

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
        public async Task<IActionResult> GetStaffById(string id)
        {
            var s = await _dbContext.StaffMembers
                .Include(x => x.Department)
                .Include(x => x.Designation)
                .Include(x => x.User)
                .FirstOrDefaultAsync(x => x.Id == id);

            if (s == null)
            {
                return NotFound(new { message = $"Staff member with ID '{id}' was not found." });
            }

            return Ok(new StaffMemberDto
            {
                Id = s.Id,
                StaffCode = s.StaffCode,
                FirstName = s.FirstName,
                LastName = s.LastName,
                FullName = s.FirstName + " " + s.LastName,
                Email = s.Email,
                Phone = s.Phone,
                EmergencyContact = s.EmergencyContact,
                EmergencyPhone = s.EmergencyPhone,
                DepartmentId = s.DepartmentId,
                DepartmentName = s.Department != null ? s.Department.Name : null,
                DepartmentCode = s.Department != null ? s.Department.Code : null,
                DesignationId = s.DesignationId,
                DesignationTitle = s.Designation != null ? s.Designation.Title : null,
                EmploymentType = s.EmploymentType,
                Status = s.Status,
                HireDate = s.HireDate,
                Shift = s.Shift,
                Salary = s.Salary,
                Address = s.Address,
                Notes = s.Notes,
                UserId = s.UserId,
                UserEmail = s.User != null ? s.User.Email : null,
                CreatedAt = s.CreatedAt,
                UpdatedAt = s.UpdatedAt
            });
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

            var staff = new StaffMember
            {
                StaffCode = staffCode,
                FirstName = dto.FirstName.Trim(),
                LastName = dto.LastName.Trim(),
                Email = dto.Email.Trim().ToLower(),
                Phone = dto.Phone.Trim(),
                EmergencyContact = dto.EmergencyContact?.Trim(),
                EmergencyPhone = dto.EmergencyPhone?.Trim(),
                DepartmentId = string.IsNullOrWhiteSpace(dto.DepartmentId) ? null : dto.DepartmentId,
                DesignationId = string.IsNullOrWhiteSpace(dto.DesignationId) ? null : dto.DesignationId,
                EmploymentType = string.IsNullOrWhiteSpace(dto.EmploymentType) ? "Full-time" : dto.EmploymentType.Trim(),
                Status = string.IsNullOrWhiteSpace(dto.Status) ? "Active" : dto.Status.Trim(),
                HireDate = dto.HireDate ?? DateTime.UtcNow,
                Shift = string.IsNullOrWhiteSpace(dto.Shift) ? "Morning (07:00 - 15:30)" : dto.Shift.Trim(),
                Salary = dto.Salary,
                Address = dto.Address?.Trim(),
                Notes = dto.Notes?.Trim(),
                UserId = string.IsNullOrWhiteSpace(dto.UserId) ? null : dto.UserId,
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
                details: $"Created staff member '{staff.FullName}' ({staff.StaffCode})",
                newValues: new { staff.StaffCode, staff.FullName, staff.Email, staff.DepartmentId, staff.DesignationId, staff.Status }
            );

            return CreatedAtAction(nameof(GetStaffById), new { id = staff.Id }, new { message = "Staff member created successfully.", id = staff.Id, staffCode = staff.StaffCode });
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

            var staff = await _dbContext.StaffMembers.FindAsync(id);
            if (staff == null)
            {
                return NotFound(new { message = $"Staff member with ID '{id}' was not found." });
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

            var oldValues = new { staff.StaffCode, staff.FullName, staff.Email, staff.DepartmentId, staff.DesignationId, staff.Status, staff.Shift, staff.Salary };

            staff.FirstName = dto.FirstName.Trim();
            staff.LastName = dto.LastName.Trim();
            staff.Email = dto.Email.Trim().ToLower();
            staff.Phone = dto.Phone.Trim();
            staff.EmergencyContact = dto.EmergencyContact?.Trim();
            staff.EmergencyPhone = dto.EmergencyPhone?.Trim();
            staff.DepartmentId = string.IsNullOrWhiteSpace(dto.DepartmentId) ? null : dto.DepartmentId;
            staff.DesignationId = string.IsNullOrWhiteSpace(dto.DesignationId) ? null : dto.DesignationId;
            staff.EmploymentType = string.IsNullOrWhiteSpace(dto.EmploymentType) ? staff.EmploymentType : dto.EmploymentType.Trim();
            staff.Status = string.IsNullOrWhiteSpace(dto.Status) ? staff.Status : dto.Status.Trim();
            if (dto.HireDate.HasValue) staff.HireDate = dto.HireDate.Value;
            if (!string.IsNullOrWhiteSpace(dto.Shift)) staff.Shift = dto.Shift.Trim();
            staff.Salary = dto.Salary;
            staff.Address = dto.Address?.Trim();
            staff.Notes = dto.Notes?.Trim();
            staff.UserId = string.IsNullOrWhiteSpace(dto.UserId) ? null : dto.UserId;
            staff.UpdatedAt = DateTime.UtcNow;

            await _dbContext.SaveChangesAsync();

            await _auditService.LogAsync(
                action: "UpdateStaff",
                category: "Staff",
                entityName: "StaffMember",
                entityId: id,
                details: $"Updated staff member '{staff.FullName}' ({staff.StaffCode})",
                oldValues: oldValues,
                newValues: new { staff.StaffCode, staff.FullName, staff.Email, staff.DepartmentId, staff.DesignationId, staff.Status, staff.Shift, staff.Salary }
            );

            return Ok(new { message = "Staff member updated successfully." });
        }

        // DELETE: api/staff/{id}
        [HttpDelete("{id}")]
        [Authorize(Policy = "AdminOnly")]
        public async Task<IActionResult> DeleteStaff(string id)
        {
            var staff = await _dbContext.StaffMembers.FindAsync(id);
            if (staff == null)
            {
                return NotFound(new { message = $"Staff member with ID '{id}' was not found." });
            }

            _dbContext.StaffMembers.Remove(staff);
            await _dbContext.SaveChangesAsync();

            await _auditService.LogAsync(
                action: "DeleteStaff",
                category: "Staff",
                entityName: "StaffMember",
                entityId: id,
                details: $"Deleted staff member '{staff.FullName}' ({staff.StaffCode})",
                oldValues: new { staff.StaffCode, staff.FullName, staff.Email }
            );

            return Ok(new { message = $"Staff member '{staff.FullName}' deleted successfully." });
        }

        // PATCH: api/staff/{id}/status
        [HttpPatch("{id}/status")]
        [Authorize(Policy = "AdminOnly")]
        public async Task<IActionResult> UpdateStatus(string id, [FromBody] UpdateStaffStatusDto dto)
        {
            var staff = await _dbContext.StaffMembers.FindAsync(id);
            if (staff == null)
            {
                return NotFound(new { message = $"Staff member with ID '{id}' was not found." });
            }

            var oldStatus = staff.Status;
            staff.Status = dto.Status.Trim();
            staff.UpdatedAt = DateTime.UtcNow;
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
            var staff = await _dbContext.StaffMembers.FindAsync(id);
            if (staff == null)
            {
                return NotFound(new { message = $"Staff member with ID '{id}' was not found." });
            }

            var oldShift = staff.Shift;
            staff.Shift = dto.Shift.Trim();
            staff.UpdatedAt = DateTime.UtcNow;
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
        public async Task<IActionResult> LinkUser(string id, [FromBody] string? userId)
        {
            var staff = await _dbContext.StaffMembers.FindAsync(id);
            if (staff == null)
            {
                return NotFound(new { message = $"Staff member with ID '{id}' was not found." });
            }

            var oldUserId = staff.UserId;
            if (!string.IsNullOrWhiteSpace(userId))
            {
                var user = await _dbContext.Users.FindAsync(userId);
                if (user == null)
                {
                    return NotFound(new { message = $"User account with ID '{userId}' was not found." });
                }
                staff.UserId = userId;
            }
            else
            {
                staff.UserId = null;
            }

            staff.UpdatedAt = DateTime.UtcNow;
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

            return Ok(new { message = "User linkage updated successfully." });
        }
    }
}
