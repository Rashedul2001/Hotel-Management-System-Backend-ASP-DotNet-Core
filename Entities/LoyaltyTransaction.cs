using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Hotel_Management_System_Backend_dotNet.Entities
{
    public class LoyaltyTransaction
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Required]
        [MaxLength(450)]
        public string UserId { get; set; } = string.Empty;

        [ForeignKey(nameof(UserId))]
        public ApplicationUser? User { get; set; }

        public Guid? BookingId { get; set; }

        [ForeignKey(nameof(BookingId))]
        public Booking? Booking { get; set; }

        /// <summary>Earn | Redeem | Bonus | Adjust | Refund</summary>
        [Required]
        [MaxLength(30)]
        public string TransactionType { get; set; } = "Earn";

        public int PointsDelta { get; set; }

        public int BalanceAfter { get; set; }

        [MaxLength(300)]
        public string Description { get; set; } = string.Empty;

        [MaxLength(450)]
        public string? CreatedByUserId { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
