using System.Security.Claims;
using System.Text.Json;
using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;

namespace Hotel_Management_System_Backend_dotNet.Services.Implementations
{
    public class AuditService(
        ApplicationDbContext dbContext,
        IHttpContextAccessor httpContextAccessor,
        ILogger<AuditService> logger) : IAuditService
    {
        private readonly ApplicationDbContext _dbContext = dbContext;
        private readonly IHttpContextAccessor _httpContextAccessor = httpContextAccessor;
        private readonly ILogger<AuditService> _logger = logger;

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = false,
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
        };

        public async Task LogAsync(
            string action,
            string category,
            string entityName,
            string? entityId = null,
            string? details = null,
            object? oldValues = null,
            object? newValues = null,
            string? actorEmail = null,
            string? actorName = null,
            string? actorId = null)
        {
            try
            {
                var httpContext = _httpContextAccessor.HttpContext;
                var user = httpContext?.User;

                var userId = actorId ?? user?.FindFirstValue(ClaimTypes.NameIdentifier);
                var userEmail = actorEmail ?? user?.FindFirstValue(ClaimTypes.Email) ?? user?.Identity?.Name;
                var userName = actorName ?? user?.FindFirst("fullName")?.Value ?? userEmail ?? "System / Anonymous";

                var ipAddress = httpContext?.Connection?.RemoteIpAddress?.ToString();
                if (httpContext?.Request.Headers.TryGetValue("X-Forwarded-For", out var forwarded) == true)
                {
                    ipAddress = forwarded.ToString().Split(',').FirstOrDefault()?.Trim() ?? ipAddress;
                }

                var userAgent = httpContext?.Request.Headers.UserAgent.ToString();
                if (userAgent != null && userAgent.Length > 500)
                {
                    userAgent = userAgent[..500];
                }

                string? oldValuesJson = null;
                if (oldValues != null)
                {
                    oldValuesJson = oldValues is string strOld ? strOld : JsonSerializer.Serialize(oldValues, JsonOptions);
                }

                string? newValuesJson = null;
                if (newValues != null)
                {
                    newValuesJson = newValues is string strNew ? strNew : JsonSerializer.Serialize(newValues, JsonOptions);
                }

                var auditLog = new AuditLog
                {
                    UserId = userId,
                    UserEmail = userEmail,
                    UserName = userName,
                    Action = action,
                    Category = category,
                    EntityName = entityName,
                    EntityId = entityId,
                    Details = details,
                    OldValues = oldValuesJson,
                    NewValues = newValuesJson,
                    IpAddress = ipAddress,
                    UserAgent = userAgent,
                    Timestamp = DateTime.UtcNow
                };

                _dbContext.AuditLogs.Add(auditLog);
                await _dbContext.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                // Never break user transaction because of an audit logging failure
                _logger.LogError(ex, "Failed to record audit log for action: {Action}, entity: {EntityName}", action, entityName);
            }
        }
    }
}
