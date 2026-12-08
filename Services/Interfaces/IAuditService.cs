namespace Hotel_Management_System_Backend_dotNet.Services.Interfaces
{
    public interface IAuditService
    {
        Task LogAsync(
            string action,
            string category,
            string entityName,
            string? entityId = null,
            string? details = null,
            object? oldValues = null,
            object? newValues = null,
            string? actorEmail = null,
            string? actorName = null,
            string? actorId = null);
    }
}
