using System.ComponentModel.DataAnnotations;

namespace Hotel_Management_System_Backend_dotNet.DTOs.Logs
{
    public class AuditLogDto
    {
        public string Id { get; set; } = string.Empty;
        public string? UserId { get; set; }
        public string? UserEmail { get; set; }
        public string? UserName { get; set; }
        public string Action { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public string EntityName { get; set; } = string.Empty;
        public string? EntityId { get; set; }
        public string? Details { get; set; }
        public string? OldValues { get; set; }
        public string? NewValues { get; set; }
        public string? IpAddress { get; set; }
        public string? UserAgent { get; set; }
        public DateTime Timestamp { get; set; }
    }

    public class AuditLogSummaryDto
    {
        public int TotalCount { get; set; }
        public int TodayCount { get; set; }
        public Dictionary<string, int> ByCategory { get; set; } = new();
        public Dictionary<string, int> ByAction { get; set; } = new();
    }

    public class SystemLogDto
    {
        public string Id { get; set; } = string.Empty;
        public DateTime Timestamp { get; set; }
        public string LogLevel { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public string? SourceContext { get; set; }
        public string? Exception { get; set; }
        public string? Properties { get; set; }
        public string? TraceId { get; set; }
    }

    public class SystemLogSummaryDto
    {
        public int TotalCount { get; set; }
        public int ErrorCount { get; set; }
        public int WarningCount { get; set; }
        public int InfoCount { get; set; }
        public Dictionary<string, int> ByLevel { get; set; } = new();
    }

    public class ClientErrorLogDto
    {
        public string Id { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public string? Stack { get; set; }
        public string? Url { get; set; }
        public string? Component { get; set; }
        public string Severity { get; set; } = "Error";
        public string? UserAgent { get; set; }
        public string? IpAddress { get; set; }
        public string? UserId { get; set; }
        public string? UserEmail { get; set; }
        public bool Handled { get; set; }
        public DateTime Timestamp { get; set; }
    }

    public class CreateClientErrorLogRequestDto
    {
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
        public string? Severity { get; set; } = "Error";
    }
}
