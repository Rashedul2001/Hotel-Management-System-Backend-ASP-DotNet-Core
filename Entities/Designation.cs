using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Hotel_Management_System_Backend_dotNet.Entities
{
    public class Designation
    {
        [Key]
        public string Id { get; set; } = Guid.NewGuid().ToString();

        [Required]
        [MaxLength(100)]
        public string Title { get; set; } = string.Empty;

        [MaxLength(100)]
        public string? DepartmentId { get; set; }

        public Department? Department { get; set; }

        [MaxLength(50)]
        public string? Level { get; set; } // Executive, Management, Senior, Mid-Level, Junior, Entry

        [MaxLength(50)]
        public string DefaultRole { get; set; } = "Staff"; // Canonical role suggested when assigning this designation

        [MaxLength(100)]
        public string? DefaultShift { get; set; }

        public bool IsActive { get; set; } = true;

        [MaxLength(500)]
        public string? Description { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal? BaseSalary { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
