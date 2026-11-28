using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Hotel_Management_System_Backend_dotNet.Entities
{
    public class FolioPayment
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid();

        public Guid BookingId { get; set; }
        public Booking? Booking { get; set; }

        [Required]
        [MaxLength(30)]
        public string TransactionType { get; set; } = "Payment"; // Payment | Deposit | Refund

        [MaxLength(50)]
        public string PaymentMethod { get; set; } = "Cash"; // Cash | Card | SSLCommerz | BankTransfer | MobileBanking

        [Column(TypeName = "decimal(18,2)")]
        public decimal Amount { get; set; }

        [MaxLength(100)]
        public string? ReferenceNumber { get; set; }

        [MaxLength(400)]
        public string? Notes { get; set; }

        [MaxLength(100)]
        public string? ProcessedByUserId { get; set; }

        public DateTime PaidAt { get; set; } = DateTime.UtcNow;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
