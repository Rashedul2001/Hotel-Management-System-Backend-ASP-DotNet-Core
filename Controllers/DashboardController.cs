using Hotel_Management_System_Backend_dotNet.DTOs.Dashboard;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Hotel_Management_System_Backend_dotNet.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class DashboardController(
        IDashboardService dashboardService,
        ILogger<DashboardController> logger) : ControllerBase
    {
        private readonly IDashboardService _dashboardService = dashboardService;
        private readonly ILogger<DashboardController> _logger = logger;

        // =========================================================
        // GET /api/dashboard/overview
        // Returns the aggregated hotel PMS command center overview
        // Respects authenticated user's role and departmental scope
        // =========================================================
        [HttpGet("overview")]
        public async Task<ActionResult<DashboardOverviewResponseDto>> GetOverview(
            [FromQuery] string? period,
            CancellationToken cancellationToken)
        {
            try
            {
                var overview = await _dashboardService.GetDashboardOverviewAsync(User, period, cancellationToken);
                return Ok(overview);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error generating PMS dashboard overview for user {User}", User.Identity?.Name);
                return StatusCode(StatusCodes.Status500InternalServerError, new
                {
                    message = "An error occurred while compiling the hotel dashboard overview.",
                    error = ex.Message
                });
            }
        }

        [HttpGet("search")]
        [Authorize(Policy = "StaffAccess")]
        public async Task<ActionResult<DashboardSearchResponseDto>> Search(
            [FromQuery] string? q,
            CancellationToken cancellationToken)
        {
            var results = await _dashboardService.SearchAsync(q, cancellationToken);
            return Ok(results);
        }
    }
}
