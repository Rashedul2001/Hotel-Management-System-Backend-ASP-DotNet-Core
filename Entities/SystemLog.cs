using System.ComponentModel.DataAnnotations;

namespace Hotel_Management_System_Backend_dotNet.Entities
{
    public class SystemLog
    {
        [Key]
        public string Id { get; set; } = Guid.NewGuid().ToString();

        public DateTime Timestamp { get; set; } = DateTime.UtcNow;

        [Required]
        [MaxLength(50)]
        public string LogLevel { get; set; } = "Information"; // Verbose, Debug, Information, Warning, Error, Fatal

        [Required]
        public string Message { get; set; } = string.Empty;

        [MaxLength(255)]
        public string? SourceContext { get; set; }

        public string? Exception { get; set; }

        public string? Properties { get; set; }

        [MaxLength(100)]
        public string? TraceId { get; set; }
    }
}
