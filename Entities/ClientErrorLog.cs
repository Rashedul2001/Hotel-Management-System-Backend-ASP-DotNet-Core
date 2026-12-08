using System.ComponentModel.DataAnnotations;

namespace Hotel_Management_System_Backend_dotNet.Entities
{
    public class ClientErrorLog
    {
        [Key]
        public string Id { get; set; } = Guid.NewGuid().ToString();

        [Required]
        [MaxLength(1000)]
        public string Message { get; set; } = string.Empty;

        [MaxLength(8000)]
        public string? Stack { get; set; }

        [MaxLength(500)]
        public string? Url { get; set; }

        [MaxLength(200)]
        public string? Component { get; set; }

        [MaxLength(50)]
        public string Severity { get; set; } = "Error"; // Error, Warning, Fatal

        [MaxLength(500)]
        public string? UserAgent { get; set; }

        [MaxLength(50)]
        public string? IpAddress { get; set; }

        [MaxLength(100)]
        public string? UserId { get; set; }

        [MaxLength(150)]
        public string? UserEmail { get; set; }

        public bool Handled { get; set; } = false;

        public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    }
}
