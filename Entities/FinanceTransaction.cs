using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Hotel_Management_System_Backend_dotNet.Entities
{
    public class FinanceTransaction
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Required]
        [MaxLength(30)]
        public string Type { get; set; } = "Income"; // Income | Expense

        [Required]
        [MaxLength(80)]
        public string Category { get; set; } = "Other"; // RoomBooking | RoomService | FolioCharge | ManualIncome | Payroll | FundRequest | InventoryPurchase | Utility | Maintenance | Refund | Other

        [Required]
        [MaxLength(200)]
        public string Title { get; set; } = string.Empty;

        [MaxLength(800)]
        public string? Description { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal Amount { get; set; }

        [MaxLength(50)]
        public string PaymentMethod { get; set; } = "Cash"; // Cash | Card | SSLCommerz | BankTransfer | MobileBanking

        [MaxLength(100)]
        public string? DepartmentId { get; set; }
        public Department? Department { get; set; }

        [MaxLength(60)]
        public string? ReferenceType { get; set; }

        [MaxLength(100)]
        public string? ReferenceId { get; set; }

        [MaxLength(100)]
        public string? RecordedByUserId { get; set; }

        public DateTime TransactionDate { get; set; } = DateTime.UtcNow;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
