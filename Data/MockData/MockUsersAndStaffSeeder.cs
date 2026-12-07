using Hotel_Management_System_Backend_dotNet.Common.Constants;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Entities.Authorization;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Data.MockData;

/// <summary>
/// Result container returning seeded canonical staff/manager/admin and guest actors so
/// downstream booking, ledger, task, payroll, and audit seeders reference authentic DB identities.
/// </summary>
public sealed class SeededPeopleContext
{
    public Dictionary<string, ApplicationUser> UsersByEmail { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, StaffMember> StaffByCode { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, StaffMember> StaffByEmail { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, Department> DepartmentsByCode { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, Designation> DesignationsByTitle { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<ApplicationUser> Guests { get; } = [];
    public ApplicationUser SuperAdmin { get; set; } = null!;
}

/// <summary>
/// Seeds the complete @velora.com hotel team (mapped 1:1 with Departments, Designations, Roles,
/// and StaffMembers) alongside 10 realistic guest personas with UserProfiles and stay preferences.
/// </summary>
public static class MockUsersAndStaffSeeder
{
    private const string DefaultPassword = "Pass@123";

    private sealed record StaffBlueprint(
        string StaffCode,
        string FirstName,
        string LastName,
        string Email,
        string Role,
        string DepartmentCode,
        string DesignationTitle,
        string Phone,
        string EmploymentType,
        string Status,
        string Shift,
        decimal? SalaryOverride,
        decimal BonusAllowance,
        decimal Deductions,
        int MonthsEmployed,
        string BankName,
        string BankAccountNumber,
        string BankBranch,
        string NationalId,
        bool IsDepartmentHead,
        string City,
        string Address
    );

    private sealed record GuestBlueprint(
        string Key,
        string FullName,
        string Email,
        string Phone,
        string NationalId,
        string? PassportNumber,
        DateOnly DateOfBirth,
        string Address,
        string City,
        string Country,
        string PostalCode,
        string PreferredRoomType,
        string PreferredBedType,
        string PreferredFloor,
        string SmokingPreference,
        string About,
        bool IsVipOverride,
        string? VipNotes,
        int[] FavoriteRoomNumbers
    );

    private static readonly StaffBlueprint[] CanonicalStaff =
    [
        // Executive & Admin
        new("STF-1002", "Nadia", "Rahman", "admin@velora.com", Roles.Admin, "ADM", "IT Systems Specialist",
            "+880 1711-200102", "Full-time", "Active", "General (9:00 AM - 6:00 PM)", 68000m, 4000m, 0m, 22,
            "BRAC Bank PLC", "1501204488101", "Gulshan Branch", "1991269044102", true, "Dhaka", "House 14, Road 7, Banani, Dhaka"),
        new("STF-1003", "Farhan", "Chowdhury", "hr@velora.com", Roles.Admin, "HR", "HR Manager",
            "+880 1711-200103", "Full-time", "Active", "General (9:00 AM - 6:00 PM)", 72000m, 3500m, 0m, 19,
            "City Bank PLC", "1102334918201", "Dhanmondi Branch", "1989269044103", true, "Dhaka", "Flat 4B, House 22, Dhanmondi R/A"),

        // Front Desk Department (FDO)
        new("STF-1004", "Eleanor", "Vance", "frontdesk.manager@velora.com", Roles.FrontDeskManager, "FDO", "Front Desk Manager",
            "+880 1711-200104", "Full-time", "Active", "Morning (7:00 AM - 3:30 PM)", 68000m, 5000m, 0m, 26,
            "BRAC Bank PLC", "1501204488104", "Savar Branch", "1988269044104", true, "Dhaka", "Road 3, Savar DOHS, Savar, Dhaka"),
        new("STF-1005", "Tariqul", "Islam", "frontdesk.staff1@velora.com", Roles.Staff, "FDO", "Senior Receptionist",
            "+880 1711-200105", "Full-time", "Active", "Evening (3:00 PM - 11:30 PM)", 42000m, 2000m, 500m, 15,
            "Dutch-Bangla Bank", "1051100844105", "Savar Bazar Branch", "1994269044105", false, "Dhaka", "Bank Town, Savar, Dhaka"),
        new("STF-1006", "Sadia", "Afrin", "frontdesk.staff2@velora.com", Roles.Staff, "FDO", "Front Desk Receptionist",
            "+880 1711-200106", "Full-time", "Active", "Morning (7:00 AM - 3:30 PM)", 32000m, 1500m, 0m, 10,
            "Dutch-Bangla Bank", "1051100844106", "Savar Bazar Branch", "1997269044106", false, "Dhaka", "Genda Bazar Road, Savar, Dhaka"),
        new("STF-1007", "Mahmudul", "Karim", "frontdesk.night@velora.com", Roles.Staff, "FDO", "Night Auditor",
            "+880 1711-200107", "Full-time", "Active", "Night (11:00 PM - 7:30 AM)", 42000m, 3000m, 0m, 18,
            "City Bank PLC", "1102334918207", "Mirpur Branch", "1993269044107", false, "Dhaka", "Section 10, Mirpur, Dhaka"),
        new("STF-1008", "Arif", "Hossain", "concierge@velora.com", Roles.Staff, "FDO", "Concierge",
            "+880 1711-200108", "Full-time", "Probation", "Morning (7:00 AM - 3:30 PM)", 30000m, 0m, 0m, 1,
            "Islami Bank PLC", "2050112233108", "Savar Branch", "1999269044108", false, "Dhaka", "Radio Colony, Savar, Dhaka"),

        // Housekeeping (HKP) & Maintenance (MNT)
        new("STF-1009", "Sabina", "Yasmin", "housekeeping.manager@velora.com", Roles.HotelServiceManager, "HKP", "Executive Housekeeper",
            "+880 1711-200109", "Full-time", "Active", "Morning (7:00 AM - 3:30 PM)", 60000m, 4000m, 0m, 28,
            "BRAC Bank PLC", "1501204488109", "Savar Branch", "1986269044109", true, "Dhaka", "Thana Stand, Savar, Dhaka"),
        new("STF-1010", "Fatema", "Begum", "housekeeping.staff1@velora.com", Roles.Staff, "HKP", "Floor Supervisor",
            "+880 1711-200110", "Full-time", "Active", "Morning (7:00 AM - 3:30 PM)", 38000m, 1800m, 0m, 16,
            "Dutch-Bangla Bank", "1051100844110", "Savar Branch", "1992269044110", false, "Dhaka", "Sobujbag Lane 4, Savar, Dhaka"),
        new("STF-1011", "Rina", "Akter", "housekeeping.staff2@velora.com", Roles.Staff, "HKP", "Room Attendant",
            "+880 1711-200111", "Full-time", "Active", "Morning (7:00 AM - 3:30 PM)", 28000m, 1200m, 0m, 12,
            "Dutch-Bangla Bank", "1051100844111", "Savar Branch", "1996269044111", false, "Dhaka", "Anandapur, Savar, Dhaka"),
        new("STF-1012", "Sumaiya", "Khatun", "housekeeping.laundry@velora.com", Roles.Staff, "HKP", "Laundry Attendant",
            "+880 1711-200112", "Full-time", "Active", "General (9:00 AM - 6:00 PM)", 26000m, 1000m, 0m, 9,
            "Sonali Bank PLC", "3011200455112", "Savar Branch", "1998269044112", false, "Dhaka", "Hemayetpur, Savar, Dhaka"),
        new("STF-1013", "Rafiqul", "Haque", "maintenance.manager@velora.com", Roles.HotelServiceManager, "MNT", "Chief Maintenance Engineer",
            "+880 1711-200113", "Full-time", "Active", "General (9:00 AM - 6:00 PM)", 72000m, 4500m, 0m, 30,
            "BRAC Bank PLC", "1501204488113", "Uttara Branch", "1983269044113", true, "Dhaka", "Sector 11, Uttara, Dhaka"),
        new("STF-1014", "Zubair", "Hasan", "maintenance.staff1@velora.com", Roles.Staff, "MNT", "HVAC & Electrical Technician",
            "+880 1711-200114", "Full-time", "Active", "Evening (3:00 PM - 11:30 PM)", 45000m, 2500m, 0m, 14,
            "City Bank PLC", "1102334918214", "Savar Branch", "1992269044114", false, "Dhaka", "Nayarhat, Savar, Dhaka"),
        new("STF-1015", "Kamal", "Uddin", "maintenance.staff2@velora.com", Roles.Staff, "MNT", "General Maintenance Technician",
            "+880 1711-200115", "Full-time", "Active", "Morning (7:00 AM - 3:30 PM)", 34000m, 1500m, 0m, 11,
            "Dutch-Bangla Bank", "1051100844115", "Savar Branch", "1995269044115", false, "Dhaka", "CRP Road, Savar, Dhaka"),

        // Restaurant & F&B (FNB)
        new("STF-1016", "Anton", "Rossi", "restaurant.manager@velora.com", Roles.RestaurantManager, "FNB", "Executive Chef",
            "+880 1711-200116", "Full-time", "Active", "General (9:00 AM - 6:00 PM)", 82000m, 6000m, 0m, 24,
            "HSBC Bangladesh", "0011890044116", "Gulshan Main", "1984269044116", true, "Dhaka", "Road 55, Gulshan 2, Dhaka"),
        new("STF-1017", "Nusrat", "Jahan", "kitchen.staff1@velora.com", Roles.Staff, "FNB", "Sous Chef",
            "+880 1711-200117", "Full-time", "Active", "Evening (3:00 PM - 11:30 PM)", 52000m, 3000m, 0m, 17,
            "BRAC Bank PLC", "1501204488117", "Dhanmondi Branch", "1991269044117", false, "Dhaka", "Lalmatia Block C, Dhaka"),
        new("STF-1018", "Tanvir", "Ahmed", "dining.staff1@velora.com", Roles.Staff, "FNB", "F&B Operations Supervisor",
            "+880 1711-200118", "Full-time", "Active", "Morning (7:00 AM - 3:30 PM)", 42000m, 2000m, 0m, 13,
            "City Bank PLC", "1102334918218", "Savar Branch", "1993269044118", false, "Dhaka", "Ashulia Bazar, Savar"),
        new("STF-1019", "Imran", "Siddiqui", "dining.waiter@velora.com", Roles.Staff, "FNB", "Room Service Waiter",
            "+880 1711-200119", "Full-time", "Active", "Evening (3:00 PM - 11:30 PM)", 26000m, 1500m, 0m, 8,
            "Dutch-Bangla Bank", "1051100844119", "Savar Branch", "1998269044119", false, "Dhaka", "Jamgora, Savar, Dhaka"),
        new("STF-1020", "Salma", "Sultana", "dining.leave@velora.com", Roles.Staff, "FNB", "Room Service Waiter",
            "+880 1711-200120", "Full-time", "On Leave", "Morning (7:00 AM - 3:30 PM)", 26000m, 0m, 0m, 7,
            "Dutch-Bangla Bank", "1051100844120", "Savar Branch", "1997269044120", false, "Dhaka", "Baipayl, Savar, Dhaka"),

        // Finance (FIN) & HR Coordination (HR)
        new("STF-1021", "Zarin", "Tasnim", "finance.manager@velora.com", Roles.FinanceManager, "FIN", "Financial Controller",
            "+880 1711-200121", "Full-time", "Active", "General (9:00 AM - 6:00 PM)", 85000m, 5500m, 1200m, 25,
            "City Bank PLC", "1102334918221", "Motijheel Corporate", "1987269044121", true, "Dhaka", "Banani Chairman Bari, Dhaka"),
        new("STF-1022", "Ashfaq", "Ahmed", "finance.staff1@velora.com", Roles.Staff, "FIN", "Staff Accountant",
            "+880 1711-200122", "Full-time", "Active", "General (9:00 AM - 6:00 PM)", 48000m, 2000m, 500m, 12,
            "BRAC Bank PLC", "1501204488122", "Savar Branch", "1995269044122", false, "Dhaka", "Uttara Sector 7, Dhaka"),
        new("STF-1023", "Mehedi", "Hasan", "hr.staff@velora.com", Roles.Staff, "HR", "HR Coordinator",
            "+880 1711-200123", "Full-time", "Active", "General (9:00 AM - 6:00 PM)", 38000m, 1500m, 0m, 9,
            "City Bank PLC", "1102334918223", "Savar Branch", "1996269044123", false, "Dhaka", "Dhanmondi 27, Dhaka")
    ];

    private static readonly GuestBlueprint[] CanonicalGuests =
    [
        new("primary", "Ayaan Siddiqui", "guest@velora.com", "+880 1712-550101", "1995269088101", "BN0482911",
            new DateOnly(1995, 4, 14), "Apartment 7A, Road 11, Banani", "Dhaka", "Bangladesh", "1213",
            RoomCategories.Suite, "King", "High", "Non-smoking",
            "Regular domestic executive guest who appreciates quiet high-floor suites and late evening dining.",
            false, "Prefers fresh lime juice welcome drink and feather-free pillows.", [501, 502]),

        new("vip", "Tariq Al-Mansoor", "vip.guest@velora.com", "+971 50-884-2190", "9842100088102", "AE8849201",
            new DateOnly(1984, 11, 22), "Tower 2, Marina Plaza", "Dubai", "UAE", "00000",
            RoomCategories.Penthouse, "King", "High", "Non-smoking",
            "Managing Director of Gulf Horizon Infrastructure — quarterly diplomatic visits to Dhaka.",
            true, "Executive VIP: arrange airport chauffeur transfer and complimentary seasonal fruit basket.", [601, 602]),

        new("platinum", "Sanzida Karim", "platinum.guest@velora.com", "+880 1819-440203", "1990269088103", "BN0319822",
            new DateOnly(1990, 8, 5), "House 19, Baridhara DOHS", "Dhaka", "Bangladesh", "1206",
            RoomCategories.Executive, "King", "High", "Non-smoking",
            "Design director hosting frequent architecture workshops and long weekend retreats.",
            false, "Enjoys spa bookings and single-origin pour-over coffee.", [401, 504]),

        new("corporate", "Kenji Takahashi", "corporate.guest@velora.com", "+81 90-4120-8891", "892019288104", "JP9011842",
            new DateOnly(1987, 2, 19), "Minato-ku Roppongi 6-10", "Tokyo", "Japan", "106-6108",
            RoomCategories.Executive, "King", "High", "Non-smoking",
            "Senior infrastructure consultant supervising Savar industrial automation corridor.",
            false, "Needs VAT invoice prepared on checkout; quiet work corner preferred.", [401, 403]),

        new("family", "Anika Kabir", "family.guest@velora.com", "+880 1755-610205", "1991269088105", null,
            new DateOnly(1991, 6, 30), "Nasirabad Housing Society, Road 4", "Chattogram", "Bangladesh", "4000",
            RoomCategories.Family, "Queen", "Middle", "Non-smoking",
            "Family weekend getaway guest traveling with two young children.",
            false, "Requires baby crib on request and non-spicy kids dining options.", [301, 303]),

        new("silver", "Rohan Chowdhury", "silver.guest@velora.com", "+880 1911-720206", "1996269088106", null,
            new DateOnly(1996, 1, 9), "32 Zindabazar Heights", "Sylhet", "Bangladesh", "3100",
            RoomCategories.Deluxe, "King", "Middle", "Non-smoking",
            "Fintech founder visiting Dhaka clients twice a month.",
            false, null, [201, 205]),

        new("departure", "David Miller", "departure.guest@velora.com", "+44 7700-900412", "UK8821044107", "GB5120944",
            new DateOnly(1982, 9, 17), "14 Kensington Gate", "London", "United Kingdom", "W8 5NA",
            RoomCategories.Deluxe, "King", "Middle", "Non-smoking",
            "International textiles buyer visiting Savar EPZ partner factories.",
            false, "Prefers itemized printed folio invoice at Front Desk cashier.", [205, 402]),

        new("arrival", "Nabilah Rahman", "arrival.guest@velora.com", "+880 1611-330208", "1998269088108", null,
            new DateOnly(1998, 12, 3), "12 Uttara Sector 3", "Dhaka", "Bangladesh", "1230",
            RoomCategories.Deluxe, "King", "Middle", "Non-smoking",
            "Booking anniversary staycation and spa weekend.",
            false, "Requested late afternoon rose-petal turndown.", [202, 504]),

        new("pending", "Samiul Hoque", "pending.guest@velora.com", "+880 1718-880209", "1993269088109", null,
            new DateOnly(1993, 5, 25), "Plot 8, Bashundhara R/A", "Dhaka", "Bangladesh", "1229",
            RoomCategories.Standard, "Queen", "Low", "Non-smoking",
            "Walk-in & phone reservation repeat visitor.",
            false, "Usually settles bill by card or mobile banking upon arrival.", [102, 101]),

        new("newguest", "Tasneem Haque", "new.guest@velora.com", "+880 1552-910210", "2000269088110", null,
            new DateOnly(2000, 3, 18), "Apartment 3C, Lalmatia", "Dhaka", "Bangladesh", "1207",
            RoomCategories.Standard, "Queen", "Low", "Non-smoking",
            "First-time online registrant planning an upcoming weekend getaway.",
            false, null, [101, 201])
    ];

    public static async Task<SeededPeopleContext> SeedPeopleAsync(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager,
        List<Room> rooms,
        IProgress<string>? _ = null)
    {
        var result = new SeededPeopleContext();

        var departments = await context.Departments.ToListAsync();
        foreach (var d in departments)
        {
            result.DepartmentsByCode[d.Code] = d;
        }

        var designations = await context.Designations.ToListAsync();
        foreach (var dg in designations)
        {
            result.DesignationsByTitle[dg.Title] = dg;
        }

        // 1. Link SuperAdmin rashedul@rk.com to Executive Management (STF-1001) so My HR & Payslips works
        var superAdmin = await userManager.FindByEmailAsync("rashedul@rk.com");
        if (superAdmin is null)
        {
            var superUsers = await userManager.GetUsersInRoleAsync(Roles.SuperAdmin);
            superAdmin = superUsers.FirstOrDefault() ?? await context.Users.FirstAsync();
        }
        result.SuperAdmin = superAdmin;
        result.UsersByEmail[superAdmin.Email!] = superAdmin;

        result.DepartmentsByCode.TryGetValue("MGT", out var mgtDept);
        result.DesignationsByTitle.TryGetValue("General Manager", out var gmDesig);

        await EnsureSuperAdminProfileAndStaffAsync(context, superAdmin, mgtDept, gmDesig, result);

        // 2. Create/Sync Canonical @velora.com Staff & Managers
        var now = DateTime.UtcNow;
        foreach (var spec in CanonicalStaff)
        {
            result.DepartmentsByCode.TryGetValue(spec.DepartmentCode, out var dept);
            result.DesignationsByTitle.TryGetValue(spec.DesignationTitle, out var desig);

            var user = await userManager.FindByEmailAsync(spec.Email);
            if (user is null)
            {
                user = new ApplicationUser
                {
                    UserName = spec.Email,
                    Email = spec.Email,
                    FullName = $"{spec.FirstName} {spec.LastName}",
                    PhoneNumber = spec.Phone,
                    EmailConfirmed = true,
                    PhoneNumberConfirmed = true,
                    DepartmentId = dept?.Id,
                    CreatedAt = now.AddMonths(-spec.MonthsEmployed)
                };

                var created = await userManager.CreateAsync(user, DefaultPassword);
                if (!created.Succeeded)
                {
                    throw new Exception($"Failed creating user '{spec.Email}': {string.Join("; ", created.Errors.Select(e => e.Description))}");
                }
            }
            else
            {
                user.FullName = $"{spec.FirstName} {spec.LastName}";
                user.PhoneNumber = spec.Phone;
                user.EmailConfirmed = true;
                user.PhoneNumberConfirmed = true;
                user.DepartmentId = dept?.Id;
                await userManager.UpdateAsync(user);
            }

            var currentRoles = await userManager.GetRolesAsync(user);
            if (!currentRoles.Contains(spec.Role))
            {
                if (currentRoles.Count > 0)
                {
                    await userManager.RemoveFromRolesAsync(user, currentRoles);
                }
                await userManager.AddToRoleAsync(user, spec.Role);
            }

            result.UsersByEmail[spec.Email] = user;

            await EnsureStaffUserProfileAsync(context, user, spec);

            var staff = await context.StaffMembers.FirstOrDefaultAsync(s =>
                s.UserId == user.Id || s.StaffCode == spec.StaffCode || s.Email == spec.Email);

            if (staff is null)
            {
                staff = new StaffMember
                {
                    StaffCode = spec.StaffCode,
                    FirstName = spec.FirstName,
                    LastName = spec.LastName,
                    Email = spec.Email,
                    Phone = spec.Phone,
                    EmergencyContact = "Hotel Velora HR Desk",
                    EmergencyPhone = "+880 1711-000106",
                    DepartmentId = dept?.Id,
                    DesignationId = desig?.Id,
                    EmploymentType = spec.EmploymentType,
                    Status = spec.Status,
                    HireDate = now.AddMonths(-spec.MonthsEmployed),
                    Shift = spec.Shift,
                    Salary = spec.SalaryOverride ?? desig?.BaseSalary ?? 35000m,
                    BonusAllowance = spec.BonusAllowance,
                    Deductions = spec.Deductions,
                    PaymentMethod = "BankTransfer",
                    BankName = spec.BankName,
                    BankAccountNumber = spec.BankAccountNumber,
                    BankRoutingOrBranch = spec.BankBranch,
                    NationalId = spec.NationalId,
                    TaxId = $"TIN-{spec.NationalId[^6..]}",
                    Address = spec.Address,
                    UserId = user.Id,
                    CreatedAt = now.AddMonths(-spec.MonthsEmployed),
                    UpdatedAt = now
                };
                context.StaffMembers.Add(staff);
            }
            else
            {
                staff.UserId = user.Id;
                staff.DepartmentId = dept?.Id;
                staff.DesignationId = desig?.Id;
                staff.Salary ??= spec.SalaryOverride ?? desig?.BaseSalary ?? 35000m;
            }

            result.StaffByCode[staff.StaffCode] = staff;
            result.StaffByEmail[spec.Email] = staff;
        }

        await context.SaveChangesAsync();

        // Sync Department Heads cleanly to seeded managers/admins
        foreach (var spec in CanonicalStaff.Where(s => s.IsDepartmentHead))
        {
            if (result.DepartmentsByCode.TryGetValue(spec.DepartmentCode, out var dept) &&
                result.StaffByEmail.TryGetValue(spec.Email, out var headStaff))
            {
                dept.HeadStaffId = headStaff.Id;
                dept.HeadOfDepartment = headStaff.FullName;
                dept.UpdatedAt = now;
            }
        }

        await context.SaveChangesAsync();

        // 3. Create/Sync Canonical Guests with complete UserProfiles + stay preferences
        var roomIdByNumber = rooms.ToDictionary(r => r.RoomNumber, r => r.Id.ToString());

        foreach (var g in CanonicalGuests)
        {
            var guestUser = await userManager.FindByEmailAsync(g.Email);
            if (guestUser is null)
            {
                guestUser = new ApplicationUser
                {
                    UserName = g.Email,
                    Email = g.Email,
                    FullName = g.FullName,
                    PhoneNumber = g.Phone,
                    EmailConfirmed = true,
                    PhoneNumberConfirmed = true,
                    CreatedAt = now.AddMonths(-5)
                };

                var res = await userManager.CreateAsync(guestUser, DefaultPassword);
                if (!res.Succeeded)
                {
                    throw new Exception($"Failed creating guest '{g.Email}': {string.Join("; ", res.Errors.Select(e => e.Description))}");
                }
            }
            else
            {
                guestUser.FullName = g.FullName;
                guestUser.PhoneNumber = g.Phone;
                guestUser.EmailConfirmed = true;
                guestUser.PhoneNumberConfirmed = true;
                await userManager.UpdateAsync(guestUser);
            }

            if (!await userManager.IsInRoleAsync(guestUser, Roles.Guest))
            {
                await userManager.AddToRoleAsync(guestUser, Roles.Guest);
            }

            result.UsersByEmail[g.Email] = guestUser;
            result.Guests.Add(guestUser);

            var profile = await context.UserProfiles.FirstOrDefaultAsync(p => p.UserId == guestUser.Id);
            if (profile is null)
            {
                var favIds = g.FavoriteRoomNumbers
                    .Where(num => roomIdByNumber.ContainsKey(num))
                    .Select(num => roomIdByNumber[num])
                    .ToList();

                profile = new UserProfile
                {
                    UserId = guestUser.Id,
                    PreferredName = g.FullName.Split(' ')[0],
                    NationalId = g.NationalId,
                    PassportNumber = g.PassportNumber,
                    DateOfBirth = g.DateOfBirth,
                    Address = g.Address,
                    City = g.City,
                    Country = g.Country,
                    PostalCode = g.PostalCode,
                    About = g.About,
                    PreferredRoomType = g.PreferredRoomType,
                    PreferredBedType = g.PreferredBedType,
                    PreferredFloor = g.PreferredFloor,
                    SmokingPreference = g.SmokingPreference,
                    MembershipNumber = $"VEL-LOY-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}",
                    LoyaltyTier = g.IsVipOverride ? "VIP" : "Guest",
                    IsVipOverride = g.IsVipOverride,
                    VipNotes = g.VipNotes,
                    LastLoginAt = now.AddDays(-2),
                    CreatedAt = now.AddMonths(-5),
                    UpdatedAt = now
                };
                profile.SetFavoriteRoomIds(favIds);
                context.UserProfiles.Add(profile);
            }
        }

        await context.SaveChangesAsync();
        return result;
    }

    private static async Task EnsureSuperAdminProfileAndStaffAsync(
        ApplicationDbContext context,
        ApplicationUser superAdmin,
        Department? mgtDept,
        Designation? gmDesig,
        SeededPeopleContext result)
    {
        var now = DateTime.UtcNow;

        var profile = await context.UserProfiles.FirstOrDefaultAsync(p => p.UserId == superAdmin.Id);
        if (profile is null)
        {
            context.UserProfiles.Add(new UserProfile
            {
                UserId = superAdmin.Id,
                PreferredName = "Rashedul",
                City = "Dhaka",
                Country = "Bangladesh",
                Address = "Executive Penthouse Wing, Hotel Velora",
                About = "Founder & SuperAdmin overseeing Hotel Velora platform architecture and operations.",
                MembershipNumber = $"VEL-EXEC-{superAdmin.Id[..6].ToUpperInvariant()}",
                LoyaltyTier = "VIP",
                IsVipOverride = true,
                LastLoginAt = now,
                CreatedAt = now.AddMonths(-12),
                UpdatedAt = now
            });
        }

        var stf = await context.StaffMembers.FirstOrDefaultAsync(s => s.UserId == superAdmin.Id || s.StaffCode == "STF-1001");
        if (stf is null)
        {
            stf = new StaffMember
            {
                StaffCode = "STF-1001",
                FirstName = "MD Rashedul",
                LastName = "Hasan",
                Email = superAdmin.Email ?? "rashedul@rk.com",
                Phone = string.IsNullOrWhiteSpace(superAdmin.PhoneNumber) ? "+880 1711-000100" : superAdmin.PhoneNumber,
                DepartmentId = mgtDept?.Id,
                DesignationId = gmDesig?.Id,
                EmploymentType = "Full-time",
                Status = "Active",
                HireDate = now.AddMonths(-36),
                Shift = "General (9:00 AM - 6:00 PM)",
                Salary = 140000m,
                BonusAllowance = 10000m,
                Deductions = 0m,
                PaymentMethod = "BankTransfer",
                BankName = "BRAC Bank PLC",
                BankAccountNumber = "1501204488001",
                BankRoutingOrBranch = "Gulshan Main",
                NationalId = "1990269044001",
                Address = "Executive Residence, Dhaka",
                UserId = superAdmin.Id,
                CreatedAt = now.AddMonths(-36),
                UpdatedAt = now
            };
            context.StaffMembers.Add(stf);
        }

        await context.SaveChangesAsync();

        if (mgtDept != null && string.IsNullOrWhiteSpace(mgtDept.HeadStaffId))
        {
            mgtDept.HeadStaffId = stf.Id;
            mgtDept.HeadOfDepartment = stf.FullName;
        }

        result.StaffByCode[stf.StaffCode] = stf;
        result.StaffByEmail[stf.Email] = stf;
    }

    private static async Task EnsureStaffUserProfileAsync(
        ApplicationDbContext context,
        ApplicationUser user,
        StaffBlueprint spec)
    {
        if (await context.UserProfiles.AnyAsync(p => p.UserId == user.Id))
            return;

        context.UserProfiles.Add(new UserProfile
        {
            UserId = user.Id,
            PreferredName = spec.FirstName,
            NationalId = spec.NationalId,
            Address = spec.Address,
            City = spec.City,
            Country = "Bangladesh",
            About = $"{spec.DesignationTitle} at Hotel Velora.",
            MembershipNumber = $"VEL-STF-{spec.StaffCode}",
            LoyaltyTier = "Guest",
            LastLoginAt = DateTime.UtcNow.AddDays(-1),
            CreatedAt = DateTime.UtcNow.AddMonths(-spec.MonthsEmployed),
            UpdatedAt = DateTime.UtcNow
        });
    }
}
