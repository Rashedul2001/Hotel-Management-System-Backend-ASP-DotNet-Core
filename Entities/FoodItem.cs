using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Hotel_Management_System_Backend_dotNet.Entities
{
    public class FoodItem
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid();

        [Required]
        [MaxLength(150)]
        public string Name { get; set; } = string.Empty;

        [MaxLength(1000)]
        public string Description { get; set; } = string.Empty;

        [Required]
        [MaxLength(50)]
        public string Category { get; set; } = "Main Courses"; // "Breakfast", "Main Courses", "Beverages", "Desserts", "Snacks", "Curd & Dairy"

        [MaxLength(100)]
        public string SubCategory { get; set; } = string.Empty;

        [Column(TypeName = "decimal(18,2)")]
        public decimal Price { get; set; }

        [MaxLength(500)]
        public string ImageUrl { get; set; } = string.Empty;

        public bool IsAvailable { get; set; } = true;
        public bool IsVegetarian { get; set; } = false;
        public bool IsSpicy { get; set; } = false;
        public int PreparationTimeMinutes { get; set; } = 20;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? UpdatedAt { get; set; }
    }
}
