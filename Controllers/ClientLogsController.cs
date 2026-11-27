using System.Collections.Concurrent;
using System.Security.Claims;
using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.DTOs.Logs;
using Hotel_Management_System_Backend_dotNet.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Controllers
{
    [Route("api/logs")]
    [ApiController]
    public class ClientLogsController(
        ApplicationDbContext dbContext,
        ILogger<ClientLogsController> logger) : ControllerBase
    {
        private readonly ApplicationDbContext _dbContext = dbContext;
        private readonly ILogger<ClientLogsController> _logger = logger;

        // In-memory rate limiting: IP -> (WindowStart, RequestCount)
        private static readonly ConcurrentDictionary<string, (DateTime WindowStart, int Count)> RateLimits = new();
        // In-memory duplicate suppression: Key (IP+MessageHash) -> LastSent
        private static readonly ConcurrentDictionary<string, DateTime> DuplicateCache = new();

        private static readonly string[] BlockedBotSubstrings =
        [
            "bot", "crawler", "spider", "headlesschrome", "phantomjs", "python", "curl", "wget", "postman"
        ];

        // POST: api/logs/client-error (Publicly accessible with safeguards)
        [HttpPost("client-error")]
        [AllowAnonymous]
        public async Task<IActionResult> LogClientError([FromBody] CreateClientErrorLogRequestDto dto)
        {
            if (dto == null || string.IsNullOrWhiteSpace(dto.Message))
            {
                return BadRequest(new { message = "Error message is required." });
            }

            var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            if (HttpContext.Request.Headers.TryGetValue("X-Forwarded-For", out var forwarded))
            {
                ip = forwarded.ToString().Split(',').FirstOrDefault()?.Trim() ?? ip;
            }

            var userAgent = HttpContext.Request.Headers.UserAgent.ToString().Trim();

            // 1. Bot & Crawler Safeguard
            if (string.IsNullOrWhiteSpace(userAgent))
            {
                return BadRequest(new { message = "Invalid client identifier." });
            }

            var lowerAgent = userAgent.ToLowerInvariant();
            if (BlockedBotSubstrings.Any(bot => lowerAgent.Contains(bot)))
            {
                // Silently accept without processing to prevent automated bot flood
                return Ok(new { accepted = false, reason = "Filtered" });
            }

            // 2. In-Memory Rate Limiting (Max 15 client errors per minute per IP)
            var now = DateTime.UtcNow;
            var window = RateLimits.AddOrUpdate(
                ip,
                _ => (now, 1),
                (_, current) =>
                {
                    if (now - current.WindowStart > TimeSpan.FromMinutes(1))
                    {
                        return (now, 1);
                    }
                    return (current.WindowStart, current.Count + 1);
                }
            );

            if (window.Count > 15)
            {
                return StatusCode(StatusCodes.Status429TooManyRequests, new
                {
                    message = "Too many error reports submitted. Please wait before submitting additional reports."
                });
            }

            // 3. Duplicate Suppression Safeguard (Suppress same error message from same IP within 60s)
            var deduplicationKey = $"{ip}:{dto.Message.Trim().GetHashCode()}";
            if (DuplicateCache.TryGetValue(deduplicationKey, out var lastReported))
            {
                if (now - lastReported < TimeSpan.FromSeconds(60))
                {
                    return Ok(new { accepted = true, deduplicated = true });
                }
            }
            DuplicateCache[deduplicationKey] = now;

            // Prune duplicate cache if getting large
            if (DuplicateCache.Count > 1000)
            {
                var cutoff = now.AddMinutes(-5);
                foreach (var item in DuplicateCache.Where(kv => kv.Value < cutoff).Take(200))
                {
                    DuplicateCache.TryRemove(item.Key, out _);
                }
            }

            // 4. Payload Sanitization & Truncation
            var sanitizedMessage = dto.Message.Trim();
            if (sanitizedMessage.Length > 1000)
            {
                sanitizedMessage = sanitizedMessage[..1000];
            }

            var sanitizedStack = dto.Stack?.Trim();
            if (sanitizedStack != null && sanitizedStack.Length > 8000)
            {
                sanitizedStack = sanitizedStack[..8000];
            }

            var sanitizedUrl = dto.Url?.Trim();
            if (sanitizedUrl != null && sanitizedUrl.Length > 500)
            {
                sanitizedUrl = sanitizedUrl[..500];
            }

            var sanitizedComponent = dto.Component?.Trim();
            if (sanitizedComponent != null && sanitizedComponent.Length > 200)
            {
                sanitizedComponent = sanitizedComponent[..200];
            }

            var user = HttpContext.User;
            var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);
            var userEmail = user.FindFirstValue(ClaimTypes.Email);

            var entry = new ClientErrorLog
            {
                Message = sanitizedMessage,
                Stack = sanitizedStack,
                Url = sanitizedUrl,
                Component = sanitizedComponent,
                Severity = string.IsNullOrWhiteSpace(dto.Severity) ? "Error" : dto.Severity.Trim(),
                UserAgent = userAgent.Length > 500 ? userAgent[..500] : userAgent,
                IpAddress = ip,
                UserId = userId,
                UserEmail = userEmail,
                Timestamp = now,
                Handled = false
            };

            _dbContext.ClientErrorLogs.Add(entry);
            await _dbContext.SaveChangesAsync();

            return Ok(new { accepted = true, id = entry.Id });
        }

        // GET: api/logs/client-errors (PMS access only)
        [HttpGet("client-errors")]
        [Authorize(Roles = "SuperAdmin,Admin")]
        public async Task<IActionResult> GetClientErrors(
            [FromQuery] string? search,
            [FromQuery] string? severity,
            [FromQuery] DateTime? startDate,
            [FromQuery] DateTime? endDate,
            [FromQuery] int page = 1,
            [FromQuery] int limit = 50)
        {
            var query = _dbContext.ClientErrorLogs.AsQueryable();

            if (!string.IsNullOrWhiteSpace(severity) && severity.ToLower() != "all")
            {
                query = query.Where(c => c.Severity.ToLower() == severity.ToLower());
            }

            if (startDate.HasValue)
            {
                query = query.Where(c => c.Timestamp >= startDate.Value.ToUniversalTime());
            }

            if (endDate.HasValue)
            {
                query = query.Where(c => c.Timestamp <= endDate.Value.ToUniversalTime());
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                query = query.Where(c =>
                    c.Message.ToLower().Contains(term) ||
                    (c.Url != null && c.Url.ToLower().Contains(term)) ||
                    (c.Component != null && c.Component.ToLower().Contains(term)) ||
                    (c.UserEmail != null && c.UserEmail.ToLower().Contains(term))
                );
            }

            var totalCount = await query.CountAsync();

            var logs = await query
                .OrderByDescending(c => c.Timestamp)
                .Skip((page - 1) * limit)
                .Take(limit)
                .Select(c => new ClientErrorLogDto
                {
                    Id = c.Id,
                    Message = c.Message,
                    Stack = c.Stack,
                    Url = c.Url,
                    Component = c.Component,
                    Severity = c.Severity,
                    UserAgent = c.UserAgent,
                    IpAddress = c.IpAddress,
                    UserId = c.UserId,
                    UserEmail = c.UserEmail,
                    Handled = c.Handled,
                    Timestamp = c.Timestamp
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

        [HttpGet("client-errors/summary")]
        [Authorize(Roles = "SuperAdmin,Admin")]
        public async Task<IActionResult> GetClientErrorSummary()
        {
            var total = await _dbContext.ClientErrorLogs.CountAsync();
            return Ok(new { total });
        }
    }
}
