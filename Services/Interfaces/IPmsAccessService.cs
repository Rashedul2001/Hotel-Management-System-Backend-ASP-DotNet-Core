using System.Security.Claims;
using Hotel_Management_System_Backend_dotNet.Entities.Authorization;

namespace Hotel_Management_System_Backend_dotNet.Services.Interfaces;

public sealed record PmsCallerContext(
    string UserId,
    string FullName,
    string Email,
    IReadOnlyList<string> Roles,
    string? DepartmentId,
    string? DepartmentName,
    string? DepartmentCode,
    string? DepartmentScope,
    string? LinkedStaffId,
    string? DesignationTitle,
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

        var rawScope = departmentScopeOrName.Trim();
        var normalizedTarget = DepartmentScopes.Normalize(rawScope);

        if (IsFrontDeskManager &&
            (string.Equals(normalizedTarget, DepartmentScopes.FrontDesk, StringComparison.OrdinalIgnoreCase) ||
             rawScope.Contains("FrontDesk", StringComparison.OrdinalIgnoreCase) ||
             rawScope.Contains("Front Desk", StringComparison.OrdinalIgnoreCase) ||
             rawScope.Contains("Concierge", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        if (IsHotelServiceManager &&
            (string.Equals(normalizedTarget, DepartmentScopes.Housekeeping, StringComparison.OrdinalIgnoreCase) ||
             string.Equals(normalizedTarget, DepartmentScopes.Maintenance, StringComparison.OrdinalIgnoreCase) ||
             rawScope.Contains("HotelService", StringComparison.OrdinalIgnoreCase) ||
             rawScope.Contains("Hotel Service", StringComparison.OrdinalIgnoreCase) ||
             rawScope.Contains("Housekeeping", StringComparison.OrdinalIgnoreCase) ||
             rawScope.Contains("Maintenance", StringComparison.OrdinalIgnoreCase) ||
             rawScope.Contains("Engineering", StringComparison.OrdinalIgnoreCase) ||
             rawScope.Contains("Linen", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        if (IsRestaurantManager &&
            (string.Equals(normalizedTarget, DepartmentScopes.Restaurant, StringComparison.OrdinalIgnoreCase) ||
             rawScope.Contains("Restaurant", StringComparison.OrdinalIgnoreCase) ||
             rawScope.Contains("Food", StringComparison.OrdinalIgnoreCase) ||
             rawScope.Contains("Kitchen", StringComparison.OrdinalIgnoreCase) ||
             rawScope.Contains("Beverage", StringComparison.OrdinalIgnoreCase) ||
             rawScope.Contains("F&B", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        if (IsFinanceManager &&
            (string.Equals(normalizedTarget, DepartmentScopes.Finance, StringComparison.OrdinalIgnoreCase) ||
             rawScope.Contains("Finance", StringComparison.OrdinalIgnoreCase) ||
             rawScope.Contains("Accounting", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        // Canonical scope comparison for operational staff or department-scoped users
        if (!string.IsNullOrWhiteSpace(DepartmentScope) &&
            !string.Equals(DepartmentScope, DepartmentScopes.General, StringComparison.OrdinalIgnoreCase))
        {
            if (string.Equals(DepartmentScope, normalizedTarget, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (rawScope.Contains("HotelService", StringComparison.OrdinalIgnoreCase) ||
                rawScope.Contains("Hotel Service", StringComparison.OrdinalIgnoreCase))
            {
                if (string.Equals(DepartmentScope, DepartmentScopes.Housekeeping, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(DepartmentScope, DepartmentScopes.Maintenance, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(DepartmentName) &&
            (rawScope.Contains(DepartmentName, StringComparison.OrdinalIgnoreCase) ||
             DepartmentName.Contains(rawScope, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        return false;
    }

    public bool CanAccessDepartmentRecord(string? targetDepartmentId, string? targetDepartmentScope, string? targetDepartmentName)
    {
        if (IsAdmin) return true;
        if (!IsAnyManager && !IsStaff) return false;

        if (!string.IsNullOrWhiteSpace(DepartmentId) &&
            !string.IsNullOrWhiteSpace(targetDepartmentId) &&
            string.Equals(DepartmentId, targetDepartmentId, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!string.IsNullOrWhiteSpace(targetDepartmentScope) &&
            !string.Equals(targetDepartmentScope, DepartmentScopes.General, StringComparison.OrdinalIgnoreCase))
        {
            return CanAccessDepartmentScope(targetDepartmentScope);
        }

        if (!string.IsNullOrWhiteSpace(targetDepartmentName))
        {
            return CanAccessDepartmentScope(targetDepartmentName);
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
