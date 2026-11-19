using System.Security.Claims;
using Hotel_Management_System_Backend_dotNet.DTOs.Dashboard;

namespace Hotel_Management_System_Backend_dotNet.Services.Interfaces
{
    public interface IDashboardService
    {
        Task<DashboardOverviewResponseDto> GetDashboardOverviewAsync(
            ClaimsPrincipal userPrincipal,
            CancellationToken cancellationToken = default);
    }
}
