using System.Text.Json;
using Hotel_Management_System_Backend_dotNet.Entities;
using Serilog.Core;
using Serilog.Events;

namespace Hotel_Management_System_Backend_dotNet.Services.Logging
{
    public class PostgresSerilogSink : ILogEventSink
    {
        public void Emit(LogEvent logEvent)
        {
            try
            {
                // Filter out very verbose framework noise if needed
                if (logEvent.Level < LogEventLevel.Information)
                {
                    return;
                }

                string? sourceContext = null;
                if (logEvent.Properties.TryGetValue("SourceContext", out var sourceVal))
                {
                    sourceContext = sourceVal.ToString().Trim('\"');
                }

                // Filter out noise from EF Core execution logs if Info to keep DB clean
                if (sourceContext != null && sourceContext.StartsWith("Microsoft.EntityFrameworkCore.Database.Command") && logEvent.Level < LogEventLevel.Warning)
                {
                    return;
                }

                var message = logEvent.RenderMessage();

                string? propertiesJson = null;
                if (logEvent.Properties.Count > 0)
                {
                    var propsDict = logEvent.Properties
                        .Where(p => p.Key != "SourceContext")
                        .ToDictionary(p => p.Key, p => p.Value.ToString().Trim('\"'));

                    if (propsDict.Count > 0)
                    {
                        propertiesJson = JsonSerializer.Serialize(propsDict);
                    }
                }

                string? traceId = null;
                if (logEvent.Properties.TryGetValue("TraceId", out var traceVal))
                {
                    traceId = traceVal.ToString().Trim('\"');
                }

                var entry = new SystemLog
                {
                    Id = Guid.NewGuid().ToString(),
                    Timestamp = logEvent.Timestamp.UtcDateTime,
                    LogLevel = logEvent.Level.ToString(),
                    Message = message,
                    SourceContext = sourceContext,
                    Exception = logEvent.Exception?.ToString(),
                    Properties = propertiesJson,
                    TraceId = traceId
                };

                SystemLogQueue.Writer.TryWrite(entry);
            }
            catch
            {
                // Sinks must never throw
            }
        }
    }
}
