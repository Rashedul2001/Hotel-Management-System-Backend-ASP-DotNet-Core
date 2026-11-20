using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.DTOs.Logs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Controllers
{
    [Route("api/system-logs")]
    [ApiController]
    [Authorize(Roles = "SuperAdmin,Admin")]
    public class SystemLogsController(ApplicationDbContext dbContext) : ControllerBase
    {
        private readonly ApplicationDbContext _dbContext = dbContext;

        // GET: api/system-logs
        [HttpGet]
        public async Task<IActionResult> GetSystemLogs(
            [FromQuery] string? level,
            [FromQuery] string? search,
            [FromQuery] string? sourceContext,
            [FromQuery] DateTime? startDate,
            [FromQuery] DateTime? endDate,
            [FromQuery] int page = 1,
            [FromQuery] int limit = 50)
        {
            var query = _dbContext.SystemLogs.AsQueryable();

            if (!string.IsNullOrWhiteSpace(level) && level.ToLower() != "all")
            {
                query = query.Where(s => s.LogLevel.ToLower() == level.ToLower());
            }

            if (!string.IsNullOrWhiteSpace(sourceContext))
            {
                query = query.Where(s => s.SourceContext != null && s.SourceContext.Contains(sourceContext));
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                query = query.Where(s =>
                    s.Message.ToLower().Contains(term) ||
                    (s.SourceContext != null && s.SourceContext.ToLower().Contains(term)) ||
                    (s.Exception != null && s.Exception.ToLower().Contains(term))
                );
            }

            if (startDate.HasValue)
            {
                query = query.Where(s => s.Timestamp >= startDate.Value.ToUniversalTime());
            }

            if (endDate.HasValue)
            {
                query = query.Where(s => s.Timestamp <= endDate.Value.ToUniversalTime());
            }

            var totalCount = await query.CountAsync();

            var logs = await query
                .OrderByDescending(s => s.Timestamp)
                .Skip((page - 1) * limit)
                .Take(limit)
                .Select(s => new SystemLogDto
                {
                    Id = s.Id,
                    Timestamp = s.Timestamp,
                    LogLevel = s.LogLevel,
                    Message = s.Message,
                    SourceContext = s.SourceContext,
                    Exception = s.Exception,
                    Properties = s.Properties,
                    TraceId = s.TraceId
                })
                .ToListAsync();

            return Ok(new
            {
                total = totalCount,
                page,
                limit,
                items = logs
            });
        }

        // GET: api/system-logs/summary
        [HttpGet("summary")]
        public async Task<IActionResult> GetSystemLogSummary()
        {
            var total = await _dbContext.SystemLogs.CountAsync();
            var errors = await _dbContext.SystemLogs.CountAsync(s => s.LogLevel == "Error" || s.LogLevel == "Fatal");
            var warnings = await _dbContext.SystemLogs.CountAsync(s => s.LogLevel == "Warning");
            var info = await _dbContext.SystemLogs.CountAsync(s => s.LogLevel == "Information");

            var byLevel = await _dbContext.SystemLogs
                .GroupBy(s => s.LogLevel)
                .Select(g => new { g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.Key, x => x.Count);

            return Ok(new SystemLogSummaryDto
            {
                TotalCount = total,
                ErrorCount = errors,
                WarningCount = warnings,
                InfoCount = info,
                ByLevel = byLevel
            });
        }

        // POST: api/system-logs/cleanup
        [HttpPost("cleanup")]
        public async Task<IActionResult> ManuallyCleanupLogs([FromQuery] int days = 30)
        {
            if (days < 7) days = 7;
            var cutoff = DateTime.UtcNow.AddDays(-days);

            var deleted = await _dbContext.SystemLogs
                .Where(s => s.Timestamp < cutoff)
                .ExecuteDeleteAsync();

            return Ok(new { message = $"Cleaned up {deleted} system logs older than {days} days.", deletedCount = deleted });
        }
    }
}
