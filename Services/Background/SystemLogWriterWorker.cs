using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Services.Logging;

namespace Hotel_Management_System_Backend_dotNet.Services.Background
{
    public class SystemLogWriterWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<SystemLogWriterWorker> logger) : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory = scopeFactory;
        private readonly ILogger<SystemLogWriterWorker> _logger = logger;

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            var buffer = new List<SystemLog>(50);

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    // Wait for item or batch timeout
                    if (await SystemLogQueue.Reader.WaitToReadAsync(stoppingToken))
                    {
                        while (buffer.Count < 50 && SystemLogQueue.Reader.TryRead(out var log))
                        {
                            buffer.Add(log);
                        }

                        if (buffer.Count > 0)
                        {
                            using var scope = _scopeFactory.CreateScope();
                            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

                            db.SystemLogs.AddRange(buffer);
                            await db.SaveChangesAsync(stoppingToken);

                            buffer.Clear();
                        }
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error occurred while flushing SystemLogs to database.");
                    buffer.Clear();
                    await Task.Delay(2000, stoppingToken);
                }
            }
        }
    }
}
