namespace Hotel_Management_System_Backend_dotNet.Entities.Authorization;

public static class Roles
{
    public const string SuperAdmin = "SuperAdmin";
    public const string Admin = "Admin";
    public const string FrontDeskManager = "FrontDeskManager";
    public const string HotelServiceManager = "HotelServiceManager";
    public const string RestaurantManager = "RestaurantManager";
    public const string FinanceManager = "FinanceManager";
    public const string Staff = "Staff";
    public const string Guest = "Guest";

    // Canonical roles protected from manual rename/deletion
    public static readonly string[] SystemRoles =
    [
        SuperAdmin,
        Admin,
        FrontDeskManager,
        HotelServiceManager,
        RestaurantManager,
        FinanceManager,
        Staff,
        Guest
    ];

    public static readonly string[] AdminRoles =
    [
        SuperAdmin,
        Admin
    ];

    public static readonly string[] ManagerRoles =
    [
        FrontDeskManager,
        HotelServiceManager,
        RestaurantManager,
        FinanceManager
    ];

    public static readonly string[] PmsRoles =
    [
        SuperAdmin,
        Admin,
        FrontDeskManager,
        HotelServiceManager,
        RestaurantManager,
        FinanceManager,
        Staff
    ];

    // Startup migration map from legacy role names to renamed Manager roles
    public static readonly IReadOnlyDictionary<string, string> LegacyRoleMap =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["FrontDesk"] = FrontDeskManager,
            ["HotelService"] = HotelServiceManager,
            ["Restaurant"] = RestaurantManager
        };

    public static string? NormalizeCanonicalRole(string? roleName)
    {
        if (string.IsNullOrWhiteSpace(roleName)) return null;
        var trimmed = roleName.Trim();
        return SystemRoles.FirstOrDefault(r => string.Equals(r, trimmed, StringComparison.OrdinalIgnoreCase));
    }

    public static bool IsCanonicalRole(string? roleName) => NormalizeCanonicalRole(roleName) is not null;

    public static bool IsPmsRole(string? roleName)
    {
        var canonical = NormalizeCanonicalRole(roleName);
        return canonical is not null && !string.Equals(canonical, Guest, StringComparison.OrdinalIgnoreCase);
    }
}

public static class DepartmentScopes
{
    public const string Management = "Management";
    public const string FrontDesk = "FrontDesk";
    public const string Housekeeping = "Housekeeping";
    public const string Maintenance = "Maintenance";
    public const string Restaurant = "Restaurant";
    public const string Finance = "Finance";
    public const string General = "General";

    public static readonly string[] AllScopes =
    [
        Management,
        FrontDesk,
        Housekeeping,
        Maintenance,
        Restaurant,
        Finance,
        General
    ];

    public static string Normalize(string? scopeOrName)
    {
        var raw = (scopeOrName ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(raw)) return General;

        var exact = AllScopes.FirstOrDefault(s => string.Equals(s, raw, StringComparison.OrdinalIgnoreCase));
        if (exact is not null) return exact;

        if (raw.Contains("Front", StringComparison.OrdinalIgnoreCase) ||
            raw.Contains("Reception", StringComparison.OrdinalIgnoreCase) ||
            raw.Contains("Concierge", StringComparison.OrdinalIgnoreCase))
        {
            return FrontDesk;
        }

        if (raw.Contains("Housekeeping", StringComparison.OrdinalIgnoreCase) ||
            raw.Contains("Linen", StringComparison.OrdinalIgnoreCase) ||
            raw.Contains("Room Attendant", StringComparison.OrdinalIgnoreCase))
        {
            return Housekeeping;
        }

        if (raw.Contains("Maintenance", StringComparison.OrdinalIgnoreCase) ||
            raw.Contains("Engineering", StringComparison.OrdinalIgnoreCase) ||
            raw.Contains("HVAC", StringComparison.OrdinalIgnoreCase))
        {
            return Maintenance;
        }

        if (raw.Contains("HotelService", StringComparison.OrdinalIgnoreCase) ||
            raw.Contains("Hotel Service", StringComparison.OrdinalIgnoreCase))
        {
            return Housekeeping;
        }

        if (raw.Contains("Restaurant", StringComparison.OrdinalIgnoreCase) ||
            raw.Contains("Food", StringComparison.OrdinalIgnoreCase) ||
            raw.Contains("Kitchen", StringComparison.OrdinalIgnoreCase) ||
            raw.Contains("Beverage", StringComparison.OrdinalIgnoreCase) ||
            raw.Contains("F&B", StringComparison.OrdinalIgnoreCase) ||
            raw.Contains("Dining", StringComparison.OrdinalIgnoreCase))
        {
            return Restaurant;
        }

        if (raw.Contains("Finance", StringComparison.OrdinalIgnoreCase) ||
            raw.Contains("Account", StringComparison.OrdinalIgnoreCase) ||
            raw.Contains("Payroll", StringComparison.OrdinalIgnoreCase))
        {
            return Finance;
        }

        if (raw.Contains("Management", StringComparison.OrdinalIgnoreCase) ||
            raw.Contains("Executive", StringComparison.OrdinalIgnoreCase) ||
            raw.Contains("Admin", StringComparison.OrdinalIgnoreCase) ||
            raw.Contains("IT", StringComparison.OrdinalIgnoreCase))
        {
            return Management;
        }

        return General;
    }
}
