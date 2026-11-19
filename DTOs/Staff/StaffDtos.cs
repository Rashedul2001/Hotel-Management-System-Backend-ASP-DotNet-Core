using System.ComponentModel.DataAnnotations;

namespace Hotel_Management_System_Backend_dotNet.DTOs.Staff
{
    public class StaffMemberDto
    {
        public string Id { get; set; } = string.Empty;
        public string StaffCode { get; set; } = string.Empty;
        public string FirstName { get; set; } = string.Empty;
        public string LastName { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Phone { get; set; } = string.Empty;
        public string? EmergencyContact { get; set; }
        public string? EmergencyPhone { get; set; }
        public string? DepartmentId { get; set; }
        public string? DepartmentName { get; set; }
        public string? DepartmentCode { get; set; }
        public string? DesignationId { get; set; }
        public string? DesignationTitle { get; set; }
        public string EmploymentType { get; set; } = "Full-time";
        public string Status { get; set; } = "Active";
        public DateTime HireDate { get; set; }
        public string? Shift { get; set; }
        public decimal? Salary { get; set; }
        public string? Address { get; set; }
        public string? Notes { get; set; }
        public string? UserId { get; set; }
        public string? UserEmail { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
    }

    public class CreateOrUpdateStaffDto
    {
        public string? StaffCode { get; set; }

        [Required]
        [MaxLength(100)]
        public string FirstName { get; set; } = string.Empty;

        [Required]
        [MaxLength(100)]
        public string LastName { get; set; } = string.Empty;

        [Required]
        [EmailAddress]
        [MaxLength(150)]
        public string Email { get; set; } = string.Empty;

        [Required]
        [MaxLength(50)]
        public string Phone { get; set; } = string.Empty;

        [MaxLength(100)]
        public string? EmergencyContact { get; set; }

        [MaxLength(50)]
        public string? EmergencyPhone { get; set; }

        public string? DepartmentId { get; set; }
        public string? DesignationId { get; set; }

        public string EmploymentType { get; set; } = "Full-time";
        public string Status { get; set; } = "Active";
        public DateTime? HireDate { get; set; }
        public string? Shift { get; set; }
        public decimal? Salary { get; set; }
        public string? Address { get; set; }
        public string? Notes { get; set; }
        public string? UserId { get; set; }
    }

    public class UpdateStaffStatusDto
    {
        [Required]
        public string Status { get; set; } = "Active";
    }

    public class UpdateStaffShiftDto
    {
        [Required]
        public string Shift { get; set; } = "Morning (07:00 - 15:30)";
    }

    public class StaffSummaryDto
    {
        public int TotalStaff { get; set; }
        public int ActiveStaff { get; set; }
        public int OnLeaveStaff { get; set; }
        public int ProbationStaff { get; set; }
        public int TotalDepartments { get; set; }
        public Dictionary<string, int> StaffByDepartment { get; set; } = new();
        public Dictionary<string, int> StaffByShift { get; set; } = new();
    }
}
