using System.ComponentModel.DataAnnotations;

namespace Hotel_Management_System_Backend_dotNet.Entities
{
    public class RoomServiceOrder
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Required]
        [MaxLength(50)]
        public string OrderNumber { get; set; } = string.Empty; // e.g. "ORD-1042"

        public Guid? BookingId { get; set; }
        public Booking? Booking { get; set; }

        [Required]
        [MaxLength(100)]
        public string Destination { get; set; } = string.Empty; // e.g. "Room 402"

        [Required]
        [MaxLength(500)]
        public string ItemsSummary { get; set; } = string.Empty; // e.g. "Club Sandwich, Fresh Mango Juice"

        public decimal TotalAmount { get; set; }

        [MaxLength(50)]
        public string Status { get; set; } = "Pending"; // "Pending" | "InPreparation" | "OutForDelivery" | "Delivered" | "Cancelled"

        [MaxLength(50)]
        public string PaymentStatus { get; set; } = "RoomCharge"; // "Paid" | "RoomCharge" | "PendingPayment"

        [MaxLength(50)]
        public string PaymentMethod { get; set; } = "RoomCharge"; // "Cash" | "Card" | "SSLCommerz" | "RoomCharge"

        [MaxLength(50)]
        public string OrderCategory { get; set; } = "InRoomDining"; // "InRoomDining" | "Restaurant" | "Poolside" | "Special"

        public DateTime OrderTime { get; set; } = DateTime.UtcNow;
        public DateTime? DeliveredAt { get; set; }
    }
}
