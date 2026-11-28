using System.Security.Claims;

namespace Hotel_Management_System_Backend_dotNet.Services.Interfaces;

public sealed record PmsCallerContext(
    string UserId,
    string FullName,
    string Email,
    IReadOnlyList<string> Roles,
    string? DepartmentId,
    string? DepartmentName,
    string? DepartmentCode,
    string? LinkedStaffId,
    bool IsSuperAdmin,
    bool IsAdmin,
    bool IsFrontDeskManager,
    bool IsHotelServiceManager,
    bool IsRestaurantManager,
    bool IsFinanceManager,
    bool IsStaff
)
{
    public bool IsAnyManager =>
        IsSuperAdmin || IsAdmin || IsFrontDeskManager || IsHotelServiceManager || IsRestaurantManager || IsFinanceManager;

    public bool CanAccessDepartmentScope(string? departmentScopeOrName)
    {
        if (IsAdmin) return true;
        if (string.IsNullOrWhiteSpace(departmentScopeOrName)) return false;

        var scope = departmentScopeOrName.Trim();

        if (IsFrontDeskManager &&
            (scope.Contains("FrontDesk", StringComparison.OrdinalIgnoreCase) ||
             scope.Contains("Front Desk", StringComparison.OrdinalIgnoreCase) ||
             scope.Contains("Concierge", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        if (IsHotelServiceManager &&
            (scope.Contains("HotelService", StringComparison.OrdinalIgnoreCase) ||
             scope.Contains("Hotel Service", StringComparison.OrdinalIgnoreCase) ||
             scope.Contains("Housekeeping", StringComparison.OrdinalIgnoreCase) ||
             scope.Contains("Maintenance", StringComparison.OrdinalIgnoreCase) ||
             scope.Contains("Engineering", StringComparison.OrdinalIgnoreCase) ||
             scope.Contains("Linen", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        if (IsRestaurantManager &&
            (scope.Contains("Restaurant", StringComparison.OrdinalIgnoreCase) ||
             scope.Contains("Food", StringComparison.OrdinalIgnoreCase) ||
             scope.Contains("Kitchen", StringComparison.OrdinalIgnoreCase) ||
             scope.Contains("Beverage", StringComparison.OrdinalIgnoreCase) ||
             scope.Contains("F&B", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        if (IsFinanceManager &&
            (scope.Contains("Finance", StringComparison.OrdinalIgnoreCase) ||
             scope.Contains("Accounting", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        if (!string.IsNullOrWhiteSpace(DepartmentName) &&
            (scope.Contains(DepartmentName, StringComparison.OrdinalIgnoreCase) ||
             DepartmentName.Contains(scope, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        return false;
    }
}

public interface IPmsAccessService
{
    Task<PmsCallerContext?> GetCallerContextAsync(ClaimsPrincipal principal, CancellationToken cancellationToken = default);
    Task<bool> IsTargetProtectedSuperAdminAsync(string targetUserId);
    bool CanModifyTargetRoles(PmsCallerContext caller, IEnumerable<string> targetCurrentRoles, IEnumerable<string>? requestedRoles = null);
    string NormalizeInventoryScope(string? rawScopeOrDepartmentName);
}
