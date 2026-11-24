namespace Hotel_Management_System_Backend_dotNet.Entities.Authorization;

public static class Roles
{
    public const string SuperAdmin = "SuperAdmin";
    public const string Admin = "Admin";
    public const string FrontDesk = "FrontDesk";
    public const string HotelService = "HotelService";
    public const string Restaurant = "Restaurant";
    public const string Guest = "Guest";

    // Backward-compatible alias for existing accounts
    public const string Staff = "Staff";

    public static readonly string[] SystemRoles =
    [
        SuperAdmin,
        Admin,
        FrontDesk,
        HotelService,
        Restaurant,
        Guest
    ];
}
