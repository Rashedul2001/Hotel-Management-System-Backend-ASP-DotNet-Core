using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Hotel_Management_System_Backend_dotNet.Entities
{
    public class FundRequest
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Required]
        [MaxLength(40)]
        public string RequestCode { get; set; } = string.Empty;

        [Required]
        [MaxLength(200)]
        public string Title { get; set; } = string.Empty;

        [MaxLength(1000)]
        public string? Description { get; set; }

        [MaxLength(80)]
        public string Category { get; set; } = "Operations"; // InventoryPurchase | Maintenance | KitchenSupplies | HousekeepingSupplies | Operations | Other

        [Column(TypeName = "decimal(18,2)")]
        public decimal Amount { get; set; }

        [MaxLength(100)]
        public string? DepartmentId { get; set; }
        public Department? Department { get; set; }

        [MaxLength(80)]
        public string? DepartmentName { get; set; }

        [Required]
        [MaxLength(100)]
        public string RequestedByUserId { get; set; } = string.Empty;
        public ApplicationUser? RequestedByUser { get; set; }

        [MaxLength(30)]
        public string Status { get; set; } = "Pending"; // Pending | Approved | Rejected | Disbursed

        [MaxLength(100)]
        public string? ReviewedByUserId { get; set; }
        public DateTime? ReviewedAt { get; set; }

        [MaxLength(500)]
        public string? RejectionReason { get; set; }

        [MaxLength(500)]
        public string? DisbursementNotes { get; set; }

        public Guid? FinanceTransactionId { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }
}
