using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Hotel_Management_System_Backend_dotNet.Entities
{
    public class SalaryPayment
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Required]
        [MaxLength(100)]
        public string StaffMemberId { get; set; } = string.Empty;
        public StaffMember? StaffMember { get; set; }

        [MaxLength(100)]
        public string? UserId { get; set; }

        [Required]
        [MaxLength(30)]
        public string PayPeriod { get; set; } = string.Empty; // e.g., "2026-11"

        [Column(TypeName = "decimal(18,2)")]
        public decimal BaseSalary { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal Bonus { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal Deductions { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal NetAmount { get; set; }

        [MaxLength(40)]
        public string PaymentMethod { get; set; } = "BankTransfer";

        [MaxLength(30)]
        public string Status { get; set; } = "Paid"; // Paid | Pending

        [MaxLength(400)]
        public string? Notes { get; set; }

        [MaxLength(100)]
        public string? PaidByUserId { get; set; }

        public Guid? FinanceTransactionId { get; set; }

        public DateTime PaidAt { get; set; } = DateTime.UtcNow;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
