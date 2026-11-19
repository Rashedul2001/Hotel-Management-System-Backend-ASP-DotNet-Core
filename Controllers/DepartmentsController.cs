using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.DTOs.Department;
using Hotel_Management_System_Backend_dotNet.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Controllers
{
    [Route("api/departments")]
    [ApiController]
    public class DepartmentsController(ApplicationDbContext dbContext) : ControllerBase
    {
        private readonly ApplicationDbContext _dbContext = dbContext;

        // GET: api/departments
        [HttpGet]
        public async Task<IActionResult> GetDepartments()
        {
            var departments = await _dbContext.Departments
                .Include(d => d.StaffMembers)
                .Include(d => d.Designations)
                .OrderBy(d => d.Name)
                .Select(d => new DepartmentDto
                {
                    Id = d.Id,
                    Name = d.Name,
                    Code = d.Code,
                    Description = d.Description,
                    HeadOfDepartment = d.HeadOfDepartment,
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
                dept.Description,
                dept.HeadOfDepartment,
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
                    dg.BaseSalary
                })
            });
        }

        // POST: api/departments
        [HttpPost]
        public async Task<IActionResult> CreateDepartment([FromBody] CreateOrUpdateDepartmentDto dto)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            var codeExists = await _dbContext.Departments.AnyAsync(d => d.Code.ToUpper() == dto.Code.Trim().ToUpper());
            if (codeExists)
            {
                return Conflict(new { message = $"Department code '{dto.Code}' already exists." });
            }

            var dept = new Department
            {
                Name = dto.Name.Trim(),
                Code = dto.Code.Trim().ToUpper(),
                Description = dto.Description?.Trim(),
                HeadOfDepartment = dto.HeadOfDepartment?.Trim(),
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

            return CreatedAtAction(nameof(GetDepartmentById), new { id = dept.Id }, new DepartmentDto
            {
                Id = dept.Id,
                Name = dept.Name,
                Code = dept.Code,
                Description = dept.Description,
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

            var codeConflict = await _dbContext.Departments
                .AnyAsync(d => d.Id != id && d.Code.ToUpper() == dto.Code.Trim().ToUpper());
            if (codeConflict)
            {
                return Conflict(new { message = $"Department code '{dto.Code}' is already in use by another department." });
            }

            dept.Name = dto.Name.Trim();
            dept.Code = dto.Code.Trim().ToUpper();
            dept.Description = dto.Description?.Trim();
            dept.HeadOfDepartment = dto.HeadOfDepartment?.Trim();
            dept.Email = dto.Email?.Trim();
            dept.Phone = dto.Phone?.Trim();
            dept.Location = dto.Location?.Trim();
            dept.Budget = dto.Budget;
            dept.IsActive = dto.IsActive;
            dept.UpdatedAt = DateTime.UtcNow;

            await _dbContext.SaveChangesAsync();

            return Ok(new { message = "Department updated successfully." });
        }

        // DELETE: api/departments/{id}
        [HttpDelete("{id}")]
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
            var staffToUnlink = await _dbContext.StaffMembers.Where(s => s.DepartmentId == id).ToListAsync();
            foreach (var staff in staffToUnlink)
            {
                staff.DepartmentId = null;
            }

            var designationsToUnlink = await _dbContext.Designations.Where(dg => dg.DepartmentId == id).ToListAsync();
            foreach (var dg in designationsToUnlink)
            {
                dg.DepartmentId = null;
            }

            var usersToUnlink = await _dbContext.Users.Where(u => u.DepartmentId == id).ToListAsync();
            foreach (var user in usersToUnlink)
            {
                user.DepartmentId = null;
            }

            _dbContext.Departments.Remove(dept);
            await _dbContext.SaveChangesAsync();

            return Ok(new { message = $"Department '{dept.Name}' deleted successfully." });
        }

        // -------------------------------------------------------------
        // DESIGNATIONS (Job Titles)
        // -------------------------------------------------------------

        // GET: api/departments/designations
        [HttpGet("designations")]
        public async Task<IActionResult> GetDesignations([FromQuery] string? departmentId)
        {
            var query = _dbContext.Designations
                .Include(dg => dg.Department)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(departmentId))
            {
                query = query.Where(dg => dg.DepartmentId == departmentId);
            }

            var designations = await query
                .OrderBy(dg => dg.Title)
                .Select(dg => new DesignationDto
                {
                    Id = dg.Id,
                    Title = dg.Title,
                    DepartmentId = dg.DepartmentId,
                    DepartmentName = dg.Department != null ? dg.Department.Name : null,
                    Level = dg.Level,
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
        public async Task<IActionResult> CreateDesignation([FromBody] CreateOrUpdateDesignationDto dto)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            var designation = new Designation
            {
                Title = dto.Title.Trim(),
                DepartmentId = string.IsNullOrWhiteSpace(dto.DepartmentId) ? null : dto.DepartmentId,
                Level = dto.Level?.Trim(),
                Description = dto.Description?.Trim(),
                BaseSalary = dto.BaseSalary,
                CreatedAt = DateTime.UtcNow
            };

            _dbContext.Designations.Add(designation);
            await _dbContext.SaveChangesAsync();

            return Ok(new { message = "Designation created successfully.", id = designation.Id });
        }

        // PUT: api/departments/designations/{id}
        [HttpPut("designations/{id}")]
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

            designation.Title = dto.Title.Trim();
            designation.DepartmentId = string.IsNullOrWhiteSpace(dto.DepartmentId) ? null : dto.DepartmentId;
            designation.Level = dto.Level?.Trim();
            designation.Description = dto.Description?.Trim();
            designation.BaseSalary = dto.BaseSalary;

            await _dbContext.SaveChangesAsync();

            return Ok(new { message = "Designation updated successfully." });
        }

        // DELETE: api/departments/designations/{id}
        [HttpDelete("designations/{id}")]
        public async Task<IActionResult> DeleteDesignation(string id)
        {
            var designation = await _dbContext.Designations.FindAsync(id);
            if (designation == null)
            {
                return NotFound(new { message = $"Designation with ID '{id}' was not found." });
            }

            // Unlink staff members
            var staffToUnlink = await _dbContext.StaffMembers.Where(s => s.DesignationId == id).ToListAsync();
            foreach (var staff in staffToUnlink)
            {
                staff.DesignationId = null;
            }

            _dbContext.Designations.Remove(designation);
            await _dbContext.SaveChangesAsync();

            return Ok(new { message = "Designation deleted successfully." });
        }
    }
}
