using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.DTOs.Logs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Controllers
{
    [Route("api/audit-logs")]
    [ApiController]
    [Authorize(Roles = "SuperAdmin,Admin")]
    public class AuditLogsController(ApplicationDbContext dbContext) : ControllerBase
    {
        private readonly ApplicationDbContext _dbContext = dbContext;

        // GET: api/audit-logs
        [HttpGet]
        public async Task<IActionResult> GetAuditLogs(
            [FromQuery] string? category,
            [FromQuery] string? action,
            [FromQuery] string? search,
            [FromQuery] string? userId,
            [FromQuery] DateTime? startDate,
            [FromQuery] DateTime? endDate,
            [FromQuery] int page = 1,
            [FromQuery] int limit = 50)
        {
            var query = _dbContext.AuditLogs.AsQueryable();

            if (!string.IsNullOrWhiteSpace(category) && category.ToLower() != "all")
            {
                var categories = category
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(c => c.ToLowerInvariant())
                    .ToList();

                if (categories.Count > 0)
                {
                    query = query.Where(a => categories.Contains(a.Category.ToLower()));
                }
            }

            if (!string.IsNullOrWhiteSpace(action) && action.ToLower() != "all")
            {
                query = query.Where(a => a.Action.ToLower() == action.ToLower());
            }

            if (!string.IsNullOrWhiteSpace(userId))
            {
                query = query.Where(a => a.UserId == userId);
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                query = query.Where(a =>
                    a.Action.ToLower().Contains(term) ||
                    (a.Details != null && a.Details.ToLower().Contains(term)) ||
                    (a.EntityName != null && a.EntityName.ToLower().Contains(term)) ||
                    (a.EntityId != null && a.EntityId.ToLower().Contains(term)) ||
                    (a.UserName != null && a.UserName.ToLower().Contains(term)) ||
                    (a.UserEmail != null && a.UserEmail.ToLower().Contains(term)) ||
                    (a.IpAddress != null && a.IpAddress.Contains(term))
                );
            }

            if (startDate.HasValue)
            {
                query = query.Where(a => a.Timestamp >= startDate.Value.ToUniversalTime());
            }

            if (endDate.HasValue)
            {
                query = query.Where(a => a.Timestamp <= endDate.Value.ToUniversalTime());
            }

            var totalCount = await query.CountAsync();

            var logs = await query
                .OrderByDescending(a => a.Timestamp)
                .Skip((page - 1) * limit)
                .Take(limit)
                .Select(a => new AuditLogDto
                {
                    Id = a.Id,
                    UserId = a.UserId,
                    UserEmail = a.UserEmail,
                    UserName = a.UserName,
                    Action = a.Action,
                    Category = a.Category,
                    EntityName = a.EntityName,
                    EntityId = a.EntityId,
                    Details = a.Details,
                    OldValues = a.OldValues,
                    NewValues = a.NewValues,
                    IpAddress = a.IpAddress,
                    UserAgent = a.UserAgent,
                    Timestamp = a.Timestamp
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

        // GET: api/audit-logs/summary
        [HttpGet("summary")]
        public async Task<IActionResult> GetAuditLogSummary()
        {
            var total = await _dbContext.AuditLogs.CountAsync();
            var today = DateTime.UtcNow.Date;
            var todayCount = await _dbContext.AuditLogs.CountAsync(a => a.Timestamp >= today);

            var byCategory = await _dbContext.AuditLogs
                .GroupBy(a => a.Category)
                .Select(g => new { g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.Key, x => x.Count);

            var byAction = await _dbContext.AuditLogs
                .GroupBy(a => a.Action)
                .Select(g => new { g.Key, Count = g.Count() })
                .OrderByDescending(x => x.Count)
                .Take(10)
                .ToDictionaryAsync(x => x.Key, x => x.Count);

            return Ok(new AuditLogSummaryDto
            {
                TotalCount = total,
                TodayCount = todayCount,
                ByCategory = byCategory,
                ByAction = byAction
            });
        }

        // GET: api/audit-logs/{id}
        [HttpGet("{id}")]
        public async Task<IActionResult> GetAuditLogById(string id)
        {
            var a = await _dbContext.AuditLogs.FindAsync(id);
            if (a == null)
            {
                return NotFound(new { message = $"Audit log with ID '{id}' was not found." });
            }

            return Ok(new AuditLogDto
            {
                Id = a.Id,
                UserId = a.UserId,
                UserEmail = a.UserEmail,
                UserName = a.UserName,
                Action = a.Action,
                Category = a.Category,
                EntityName = a.EntityName,
                EntityId = a.EntityId,
                Details = a.Details,
                OldValues = a.OldValues,
                NewValues = a.NewValues,
                IpAddress = a.IpAddress,
                UserAgent = a.UserAgent,
                Timestamp = a.Timestamp
            });
        }
    }
}
