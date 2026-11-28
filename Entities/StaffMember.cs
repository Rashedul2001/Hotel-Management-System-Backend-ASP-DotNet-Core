using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Hotel_Management_System_Backend_dotNet.Entities
{
    public class StaffMember
    {
        [Key]
        public string Id { get; set; } = Guid.NewGuid().ToString();

        [Required]
        [MaxLength(50)]
        public string StaffCode { get; set; } = string.Empty;

        [Required]
        [MaxLength(100)]
        public string FirstName { get; set; } = string.Empty;

        [Required]
        [MaxLength(100)]
        public string LastName { get; set; } = string.Empty;

        [NotMapped]
        public string FullName => $"{FirstName} {LastName}".Trim();

        [Required]
        [EmailAddress]
        [MaxLength(150)]
        public string Email { get; set; } = string.Empty;

        [MaxLength(50)]
        public string Phone { get; set; } = string.Empty;

        [MaxLength(100)]
        public string? EmergencyContact { get; set; }

        [MaxLength(50)]
        public string? EmergencyPhone { get; set; }

        [MaxLength(100)]
        public string? DepartmentId { get; set; }

        public Department? Department { get; set; }

        [MaxLength(100)]
        public string? DesignationId { get; set; }

        public Designation? Designation { get; set; }

        [MaxLength(50)]
        public string EmploymentType { get; set; } = "Full-time"; // Full-time, Part-time, Contract, Intern, Seasonal

        [MaxLength(50)]
        public string Status { get; set; } = "Active"; // Active, On Leave, Probation, Suspended, Terminated

        public DateTime HireDate { get; set; } = DateTime.UtcNow;

        [MaxLength(100)]
        public string? Shift { get; set; } = "Morning (07:00 - 15:30)"; // Morning, Evening, Night, General, Flexible

        [Column(TypeName = "decimal(18,2)")]
        public decimal? Salary { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal BonusAllowance { get; set; } = 0m;

        [Column(TypeName = "decimal(18,2)")]
        public decimal Deductions { get; set; } = 0m;

        [MaxLength(40)]
        public string PaymentMethod { get; set; } = "BankTransfer"; // BankTransfer, Cash, MobileBanking

        [MaxLength(100)]
        public string? BankName { get; set; }

        [MaxLength(80)]
        public string? BankAccountNumber { get; set; }

        [MaxLength(100)]
        public string? BankRoutingOrBranch { get; set; }

        [MaxLength(80)]
        public string? NationalId { get; set; }

        [MaxLength(80)]
        public string? TaxId { get; set; }

        public DateTime? LastPaidAt { get; set; }

        public DateTime? LeavingDate { get; set; }

        [MaxLength(300)]
        public string? Address { get; set; }

        [MaxLength(1000)]
        public string? Notes { get; set; }

        [MaxLength(100)]
        public string? UserId { get; set; }

        public ApplicationUser? User { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }
}
