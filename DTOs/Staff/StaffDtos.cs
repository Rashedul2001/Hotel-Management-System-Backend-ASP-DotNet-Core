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
        public string? DepartmentScope { get; set; }
        public string? DesignationId { get; set; }
        public string? DesignationTitle { get; set; }
        public string? DesignationLevel { get; set; }
        public string? DesignationDefaultRole { get; set; }
        public string EmploymentType { get; set; } = "Full-time";
        public string Status { get; set; } = "Active";
        public DateTime HireDate { get; set; }
        public DateTime? LeavingDate { get; set; }
        public string? Shift { get; set; }
        public decimal? Salary { get; set; }
        public decimal BonusAllowance { get; set; }
        public decimal Deductions { get; set; }
        public decimal NetSalary { get; set; }
        public bool IsSalaryRedacted { get; set; }
        public string PaymentMethod { get; set; } = "BankTransfer";
        public string? BankName { get; set; }
        public string? BankAccountNumber { get; set; }
        public string? BankRoutingOrBranch { get; set; }
        public string? NationalId { get; set; }
        public string? TaxId { get; set; }
        public DateTime? LastPaidAt { get; set; }
        public string? Address { get; set; }
        public string? Notes { get; set; }
        public string? UserId { get; set; }
        public string? UserEmail { get; set; }
        public string? UserFullName { get; set; }
        public bool HasPortalAccess { get; set; }
        public List<string> Roles { get; set; } = new();
        public bool IsAccountActive { get; set; } = true;
        public bool IsProtectedSuperAdmin { get; set; }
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
        public DateTime? LeavingDate { get; set; }
        public string? Shift { get; set; }
        public decimal? Salary { get; set; }
        public decimal? BonusAllowance { get; set; }
        public decimal? Deductions { get; set; }
        public string? PaymentMethod { get; set; }
        public string? BankName { get; set; }
        public string? BankAccountNumber { get; set; }
        public string? BankRoutingOrBranch { get; set; }
        public string? NationalId { get; set; }
        public string? TaxId { get; set; }
        public string? Address { get; set; }
        public string? Notes { get; set; }
        public string? UserId { get; set; }
        public string? Role { get; set; }
        public string? Password { get; set; }
        public bool CreateUserAccount { get; set; } = true;
        public bool UnlinkUser { get; set; } = false;
    }

    public class UpdateStaffStatusDto
    {
        [Required]
        public string Status { get; set; } = "Active";
    }

    public class UpdateStaffShiftDto
    {
        [Required]
        public string Shift { get; set; } = "Morning (7:00 AM - 3:30 PM)";
    }

    public class LinkStaffUserDto
    {
        public string? UserId { get; set; }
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
