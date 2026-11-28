using System.Security.Claims;
using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Entities.Authorization;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Services.Implementations;

public sealed class PmsAccessService(
    ApplicationDbContext dbContext,
    UserManager<ApplicationUser> userManager) : IPmsAccessService
{
    private readonly ApplicationDbContext _dbContext = dbContext;
    private readonly UserManager<ApplicationUser> _userManager = userManager;

    public async Task<PmsCallerContext?> GetCallerContextAsync(
        ClaimsPrincipal principal,
        CancellationToken cancellationToken = default)
    {
        var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
        {
            return null;
        }

        var user = await _dbContext.Users
            .Include(u => u.Department)
            .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);

        if (user is null)
        {
            return null;
        }

        var roles = (await _userManager.GetRolesAsync(user)).ToList();
        var linkedStaff = await _dbContext.StaffMembers
            .Include(s => s.Department)
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.UserId == user.Id, cancellationToken);

        var deptId = user.DepartmentId ?? linkedStaff?.DepartmentId;
        var deptName = user.Department?.Name ?? linkedStaff?.Department?.Name;
        var deptCode = user.Department?.Code ?? linkedStaff?.Department?.Code;

        bool HasRole(string roleName) => roles.Any(r => string.Equals(r, roleName, StringComparison.OrdinalIgnoreCase));

        bool isSuperAdmin = HasRole(Roles.SuperAdmin);
        bool isAdmin = isSuperAdmin || HasRole(Roles.Admin);

        return new PmsCallerContext(
            UserId: user.Id,
            FullName: user.FullName,
            Email: user.Email ?? string.Empty,
            Roles: roles,
            DepartmentId: deptId,
            DepartmentName: deptName,
            DepartmentCode: deptCode,
            LinkedStaffId: linkedStaff?.Id,
            IsSuperAdmin: isSuperAdmin,
            IsAdmin: isAdmin,
            IsFrontDeskManager: HasRole(Roles.FrontDeskManager),
            IsHotelServiceManager: HasRole(Roles.HotelServiceManager),
            IsRestaurantManager: HasRole(Roles.RestaurantManager),
            IsFinanceManager: HasRole(Roles.FinanceManager),
            IsStaff: HasRole(Roles.Staff)
        );
    }

    public async Task<bool> IsTargetProtectedSuperAdminAsync(string targetUserId)
    {
        if (string.IsNullOrWhiteSpace(targetUserId)) return false;
        var targetUser = await _userManager.FindByIdAsync(targetUserId);
        if (targetUser is null) return false;
        return await _userManager.IsInRoleAsync(targetUser, Roles.SuperAdmin);
    }

    public bool CanModifyTargetRoles(
        PmsCallerContext caller,
        IEnumerable<string> targetCurrentRoles,
        IEnumerable<string>? requestedRoles = null)
    {
        if (caller.IsSuperAdmin) return true;

        if (targetCurrentRoles.Any(r => string.Equals(r, Roles.SuperAdmin, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        if (requestedRoles != null &&
            requestedRoles.Any(r => string.Equals(r, Roles.SuperAdmin, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        return caller.IsAdmin;
    }

    public string NormalizeInventoryScope(string? rawScopeOrDepartmentName)
    {
        var raw = (rawScopeOrDepartmentName ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(raw)) return "HotelService";

        if (raw.Contains("Restaurant", StringComparison.OrdinalIgnoreCase) ||
            raw.Contains("Food", StringComparison.OrdinalIgnoreCase) ||
            raw.Contains("Kitchen", StringComparison.OrdinalIgnoreCase) ||
            raw.Contains("Beverage", StringComparison.OrdinalIgnoreCase) ||
            raw.Contains("F&B", StringComparison.OrdinalIgnoreCase))
        {
            return "Restaurant";
        }

        if (raw.Contains("Front", StringComparison.OrdinalIgnoreCase) ||
            raw.Contains("Concierge", StringComparison.OrdinalIgnoreCase))
        {
            return "FrontDesk";
        }

        if (raw.Contains("Finance", StringComparison.OrdinalIgnoreCase) ||
            raw.Contains("Account", StringComparison.OrdinalIgnoreCase))
        {
            return "Finance";
        }

        return "HotelService";
    }
}
