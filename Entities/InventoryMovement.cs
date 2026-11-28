using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Hotel_Management_System_Backend_dotNet.Entities
{
    public class InventoryMovement
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid();

        public Guid InventoryItemId { get; set; }
        public InventoryItem? InventoryItem { get; set; }

        [Required]
        [MaxLength(40)]
        public string Type { get; set; } = "Restock"; // Restock | Consume | Adjustment

        public int QuantityDelta { get; set; }
        public int StockBefore { get; set; }
        public int StockAfter { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal? UnitCost { get; set; }

        [MaxLength(300)]
        public string? Reason { get; set; }

        [MaxLength(100)]
        public string? PerformedByUserId { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
