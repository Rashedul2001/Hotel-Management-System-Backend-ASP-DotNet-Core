using System.ComponentModel.DataAnnotations;

namespace Hotel_Management_System_Backend_dotNet.DTOs.UserManagement
{
    public class ManagedUserDto
    {
        public string Id { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string UserName { get; set; } = string.Empty;
        public string? PhoneNumber { get; set; }
        public string? ProfilePictureUrl { get; set; }
        public List<string> Roles { get; set; } = new();
        public string? DepartmentId { get; set; }
        public string? DepartmentName { get; set; }
        public string? DepartmentCode { get; set; }
        public string? DepartmentScope { get; set; }
        public string? LinkedStaffId { get; set; }
        public string? LinkedStaffCode { get; set; }
        public string? LinkedStaffName { get; set; }
        public string? LinkedStaffStatus { get; set; }
        public string? DesignationId { get; set; }
        public string? DesignationTitle { get; set; }
        public bool IsProtectedSuperAdmin { get; set; }
        public bool IsActive { get; set; }
        public bool PhoneNumberConfirmed { get; set; }
        public bool EmailConfirmed { get; set; }
        public bool TwoFactorEnabled { get; set; }
        public DateTime? LastLoginAt { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    public class CreateManagedUserRequestDto
    {
        [Required]
        [MaxLength(100)]
        public string FullName { get; set; } = string.Empty;

        [Required]
        [EmailAddress]
        [MaxLength(150)]
        public string Email { get; set; } = string.Empty;

        [Required]
        [MinLength(6)]
        public string Password { get; set; } = string.Empty;

        [MaxLength(50)]
        public string? PhoneNumber { get; set; }

        public List<string> Roles { get; set; } = new();

        public string? DepartmentId { get; set; }

        public string? DesignationId { get; set; }

        public string? LinkedStaffId { get; set; }

        public bool CreateStaffProfile { get; set; } = false;

        public bool IsActive { get; set; } = true;
    }

    public class UpdateManagedUserRequestDto
    {
        [Required]
        [MaxLength(100)]
        public string FullName { get; set; } = string.Empty;

        [Required]
        [EmailAddress]
        [MaxLength(150)]
        public string Email { get; set; } = string.Empty;

        [MaxLength(50)]
        public string? PhoneNumber { get; set; }

        public string? DepartmentId { get; set; }

        public string? DesignationId { get; set; }

        public string? LinkedStaffId { get; set; }

        public bool UnlinkStaff { get; set; } = false;

        public bool IsActive { get; set; } = true;
    }

    public class AssignUserRolesRequestDto
    {
        public List<string> Roles { get; set; } = new();
    }

    public class AssignUserDepartmentRequestDto
    {
        public string? DepartmentId { get; set; }
    }

    public class ResetUserPasswordRequestDto
    {
        [Required]
        [MinLength(6)]
        public string NewPassword { get; set; } = string.Empty;
    }

    public class ToggleUserStatusRequestDto
    {
        public bool IsActive { get; set; }
    }
}
