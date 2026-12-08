using System.ComponentModel.DataAnnotations;
using Hotel_Management_System_Backend_dotNet.Entities.Authorization;

namespace Hotel_Management_System_Backend_dotNet.DTOs.Department
{
    public class DepartmentDto
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Code { get; set; } = string.Empty;
        public string ScopeKey { get; set; } = DepartmentScopes.General;
        public string? Description { get; set; }
        public string? HeadStaffId { get; set; }
        public string? HeadOfDepartment { get; set; }
        public string? Email { get; set; }
        public string? Phone { get; set; }
        public string? Location { get; set; }
        public decimal? Budget { get; set; }
        public bool IsActive { get; set; }
        public int StaffCount { get; set; }
        public int DesignationsCount { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
    }

    public class CreateOrUpdateDepartmentDto
    {
        [Required]
        [MaxLength(100)]
        public string Name { get; set; } = string.Empty;

        [Required]
        [MaxLength(20)]
        public string Code { get; set; } = string.Empty;

        [MaxLength(40)]
        public string? ScopeKey { get; set; }

        [MaxLength(500)]
        public string? Description { get; set; }

        [MaxLength(100)]
        public string? HeadStaffId { get; set; }

        [MaxLength(100)]
        public string? HeadOfDepartment { get; set; }

        [MaxLength(100)]
        [EmailAddress]
        public string? Email { get; set; }

        [MaxLength(50)]
        public string? Phone { get; set; }

        [MaxLength(150)]
        public string? Location { get; set; }

        public decimal? Budget { get; set; }

        public bool IsActive { get; set; } = true;
    }

    public class DesignationDto
    {
        public string Id { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string? DepartmentId { get; set; }
        public string? DepartmentName { get; set; }
        public string? DepartmentCode { get; set; }
        public string? DepartmentScope { get; set; }
        public string? Level { get; set; }
        public string DefaultRole { get; set; } = Roles.Staff;
        public string? DefaultShift { get; set; }
        public bool IsActive { get; set; } = true;
        public string? Description { get; set; }
        public decimal? BaseSalary { get; set; }
        public int StaffCount { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    public class CreateOrUpdateDesignationDto
    {
        [Required]
        [MaxLength(100)]
        public string Title { get; set; } = string.Empty;

        [MaxLength(100)]
        public string? DepartmentId { get; set; }

        [MaxLength(50)]
        public string? Level { get; set; }

        [MaxLength(50)]
        public string? DefaultRole { get; set; } = Roles.Staff;

        [MaxLength(100)]
        public string? DefaultShift { get; set; }

        public bool IsActive { get; set; } = true;

        [MaxLength(500)]
        public string? Description { get; set; }

        public decimal? BaseSalary { get; set; }
    }
}
