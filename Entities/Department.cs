using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Hotel_Management_System_Backend_dotNet.Entities
{
    public class Department
    {
        [Key]
        public string Id { get; set; } = Guid.NewGuid().ToString();

        [Required]
        [MaxLength(100)]
        public string Name { get; set; } = string.Empty;

        [Required]
        [MaxLength(20)]
        public string Code { get; set; } = string.Empty;

        [MaxLength(500)]
        public string? Description { get; set; }

        [MaxLength(40)]
        public string ScopeKey { get; set; } = "General"; // Management, FrontDesk, Housekeeping, Maintenance, Restaurant, Finance, General

        [MaxLength(100)]
        public string? HeadStaffId { get; set; }

        public StaffMember? HeadStaff { get; set; }

        [MaxLength(100)]
        public string? HeadOfDepartment { get; set; }

        [MaxLength(100)]
        public string? Email { get; set; }

        [MaxLength(50)]
        public string? Phone { get; set; }

        [MaxLength(150)]
        public string? Location { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal? Budget { get; set; }

        public bool IsActive { get; set; } = true;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

        public ICollection<StaffMember> StaffMembers { get; set; } = new List<StaffMember>();

        public ICollection<Designation> Designations { get; set; } = new List<Designation>();
    }
}
