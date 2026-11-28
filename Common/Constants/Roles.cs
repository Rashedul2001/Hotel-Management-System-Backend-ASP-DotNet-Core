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
}
