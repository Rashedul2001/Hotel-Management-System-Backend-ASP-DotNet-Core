using Hotel_Management_System_Backend_dotNet.Data;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Services.Background
{
    public class LogCleanupWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<LogCleanupWorker> logger) : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory = scopeFactory;
        private readonly ILogger<LogCleanupWorker> _logger = logger;
        private static readonly TimeSpan Interval = TimeSpan.FromHours(12);

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            // Initial delay of 1 minute on startup to let app settle
            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await PerformCleanupAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "An error occurred during scheduled log retention cleanup.");
                }

                await Task.Delay(Interval, stoppingToken);
            }
        }

        private async Task PerformCleanupAsync(CancellationToken cancellationToken)
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var now = DateTime.UtcNow;

            // 1. Audit Logs: Retention period 60 days
            var auditCutoff = now.AddDays(-60);
            var deletedAuditLogs = await db.AuditLogs
                .Where(a => a.Timestamp < auditCutoff)
                .ExecuteDeleteAsync(cancellationToken);

            // 2. System Logs: Retention period 30 days
            var systemLogCutoff = now.AddDays(-30);
            var deletedSystemLogs = await db.SystemLogs
                .Where(s => s.Timestamp < systemLogCutoff)
                .ExecuteDeleteAsync(cancellationToken);

            // 3. Client Error Logs: Retention period 30 days
            var clientLogCutoff = now.AddDays(-30);
            var deletedClientLogs = await db.ClientErrorLogs
                .Where(c => c.Timestamp < clientLogCutoff)
                .ExecuteDeleteAsync(cancellationToken);

            if (deletedAuditLogs > 0 || deletedSystemLogs > 0 || deletedClientLogs > 0)
            {
                _logger.LogInformation(
                    "Log retention cleanup completed: Pruned {AuditCount} audit logs (>60 days), {SystemCount} system logs (>30 days), {ClientCount} client logs (>30 days).",
                    deletedAuditLogs, deletedSystemLogs, deletedClientLogs);
            }
        }
    }
}
