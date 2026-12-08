using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Hotel_Management_System_Backend_dotNet.Entities
{
    public class FolioCharge
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid();

        public Guid BookingId { get; set; }
        public Booking? Booking { get; set; }

        [Required]
        [MaxLength(200)]
        public string Description { get; set; } = string.Empty;

        [MaxLength(60)]
        public string Category { get; set; } = "Incidental"; // RoomExtension | Minibar | Laundry | ExtraBed | Transport | LateCheckout | Damage | Fee | Discount | Incidental

        public int Quantity { get; set; } = 1;

        [Column(TypeName = "decimal(18,2)")]
        public decimal UnitPrice { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal Amount { get; set; } // Positive adds to bill; negative acts as discount/credit

        [MaxLength(100)]
        public string? PostedByUserId { get; set; }

        public DateTime ChargeDate { get; set; } = DateTime.UtcNow;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
