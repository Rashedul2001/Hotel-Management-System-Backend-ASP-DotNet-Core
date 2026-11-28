using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Hotel_Management_System_Backend_dotNet.Entities
{
    public class InventoryItem
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid();

        [MaxLength(50)]
        public string? Sku { get; set; }

        [Required]
        [MaxLength(150)]
        public string ItemName { get; set; } = string.Empty;

        [Required]
        [MaxLength(100)]
        public string Category { get; set; } = string.Empty; // "Housekeeping Supplies", "Food & Beverage", "Linens", etc.

        [MaxLength(100)]
        public string? DepartmentId { get; set; }
        public Department? Department { get; set; }

        // Matches managing role scope: "HotelService" | "Restaurant" | "FrontDesk" | "Finance" | "General"
        [MaxLength(60)]
        public string DepartmentScope { get; set; } = "HotelService";

        public int CurrentStock { get; set; }
        public int ReorderThreshold { get; set; }

        [MaxLength(50)]
        public string UnitOfMeasure { get; set; } = string.Empty;

        [Column(TypeName = "decimal(18,2)")]
        public decimal UnitCost { get; set; } = 0m;

        [MaxLength(150)]
        public string? SupplierName { get; set; }

        [MaxLength(500)]
        public string? Notes { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }
}
