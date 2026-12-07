using System.Text.Json;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Entities.Authorization;
using Hotel_Management_System_Backend_dotNet.Services.Implementations;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Data.Seeds;

public static class RoleSeeder
{
    private sealed record CanonicalDepartmentSpec(
        string Name,
        string Code,
        string ScopeKey,
        string Description,
        string Location,
        string Email,
        string Phone,
        decimal Budget,
        string[] LegacyCodes
    );

    private sealed record CanonicalDesignationSpec(
        string Title,
        string DepartmentCode,
        string Level,
        decimal BaseSalary,
        string DefaultRole,
        string DefaultShift,
        string Description
    );

    private static readonly CanonicalDepartmentSpec[] CanonicalDepartments =
    [
        new("Front Desk", "FDO", DepartmentScopes.FrontDesk, "Guest reception, check-in/out, concierge, and room allocations.", "Ground Floor, Lobby West", "frontdesk@velora.com", "+880 1711-000101", 850000m, ["FD"]),
        new("Housekeeping", "HKP", DepartmentScopes.Housekeeping, "Guest room turnover, deep cleaning, laundry, and linen inventory.", "Ground Floor Service Wing", "housekeeping@velora.com", "+880 1711-000102", 1200000m, ["HK"]),
        new("Maintenance & Engineering", "MNT", DepartmentScopes.Maintenance, "HVAC, plumbing, electrical, and physical facility repairs.", "Basement B1 Technical Suite", "maintenance@velora.com", "+880 1711-000103", 950000m, []),
        new("Restaurant & F&B", "FNB", DepartmentScopes.Restaurant, "The Velora Bistro, room service dining, kitchen, and artisanal cafe.", "Level 1 Restaurant & Kitchen", "dining@velora.com", "+880 1711-000104", 1500000m, ["FB"]),
        new("Finance & Accounting", "FIN", DepartmentScopes.Finance, "Hotel financial ledger, cashier auditing, payroll, and budget approvals.", "Level 3 Admin Wing, Suite 302", "finance@velora.com", "+880 1711-000105", 600000m, []),
        new("Human Resources", "HR", DepartmentScopes.General, "Staff recruitment, onboarding, training, and employee relations.", "Level 3 Admin Wing, Suite 305", "hr@velora.com", "+880 1711-000106", 450000m, []),
        new("Administration & IT", "ADM", DepartmentScopes.Management, "PMS systems, network infrastructure, cybersecurity, and hardware.", "Level 3 Server Room & IT Office", "it@velora.com", "+880 1711-000107", 750000m, []),
        new("Executive Management", "MGT", DepartmentScopes.Management, "General hotel operations leadership, strategy, and guest satisfaction.", "Level 4 Penthouse Executive Suite", "gm@velora.com", "+880 1711-000108", 2500000m, [])
    ];

    private static readonly CanonicalDesignationSpec[] CanonicalDesignations =
    [
        // Front Desk
        new("Front Desk Manager", "FDO", "Management", 65000m, Roles.FrontDeskManager, "Morning (7:00 AM - 3:30 PM)", "Oversees daily check-in operations, room allocations, cashiering, and guest service."),
        new("Senior Receptionist", "FDO", "Senior", 42000m, Roles.Staff, "Evening (3:00 PM - 11:30 PM)", "Handles arrivals, departures, reservations, and front desk inquiries."),
        new("Front Desk Receptionist", "FDO", "Mid-Level", 32000m, Roles.Staff, "Morning (7:00 AM - 3:30 PM)", "Executes guest check-in/out, key issuance, and reservation support."),
        new("Night Auditor", "FDO", "Mid-Level", 40000m, Roles.Staff, "Night (11:00 PM - 7:30 AM)", "Balances daily accounts and manages overnight front desk operations."),
        new("Concierge", "FDO", "Junior", 30000m, Roles.Staff, "Morning (7:00 AM - 3:30 PM)", "Assists guests with luggage, transfers, local experiences, and special requests."),

        // Housekeeping
        new("Executive Housekeeper", "HKP", "Management", 58000m, Roles.HotelServiceManager, "Morning (7:00 AM - 3:30 PM)", "Manages housekeeping supervisors, linens, inspections, and room readiness."),
        new("Floor Supervisor", "HKP", "Senior", 38000m, Roles.Staff, "Morning (7:00 AM - 3:30 PM)", "Inspects cleaned suites and coordinates floor assignments."),
        new("Room Attendant", "HKP", "Entry", 28000m, Roles.Staff, "Morning (7:00 AM - 3:30 PM)", "Executes room cleaning, turnovers, and amenity restocking."),
        new("Laundry Attendant", "HKP", "Junior", 26000m, Roles.Staff, "General (9:00 AM - 6:00 PM)", "Manages hotel linen washing, pressing, and inventory distribution."),

        // Maintenance
        new("Chief Maintenance Engineer", "MNT", "Management", 70000m, Roles.HotelServiceManager, "General (9:00 AM - 6:00 PM)", "Maintains all hotel facilities, generators, and HVAC systems."),
        new("HVAC & Electrical Technician", "MNT", "Senior", 45000m, Roles.Staff, "Evening (3:00 PM - 11:30 PM)", "Services air conditioners, electrical panels, and lighting systems."),
        new("General Maintenance Technician", "MNT", "Mid-Level", 34000m, Roles.Staff, "Morning (7:00 AM - 3:30 PM)", "Handles plumbing, carpentry, and preventive room repairs."),

        // Restaurant & F&B
        new("Executive Chef", "FNB", "Management", 80000m, Roles.RestaurantManager, "General (9:00 AM - 6:00 PM)", "Leads culinary team and curates dining, room service, and banquet menus."),
        new("F&B Operations Supervisor", "FNB", "Senior", 42000m, Roles.Staff, "Morning (7:00 AM - 3:30 PM)", "Supervises restaurant seating, buffet service, and in-room dining orders."),
        new("Sous Chef", "FNB", "Senior", 52000m, Roles.Staff, "Evening (3:00 PM - 11:30 PM)", "Coordinates daily kitchen preparation and food quality standards."),
        new("Room Service Waiter", "FNB", "Entry", 26000m, Roles.Staff, "Evening (3:00 PM - 11:30 PM)", "Delivers in-room dining orders and assists dining floor guests."),

        // Finance
        new("Financial Controller", "FIN", "Executive", 85000m, Roles.FinanceManager, "General (9:00 AM - 6:00 PM)", "Manages hotel cash flows, fund disbursements, payroll, and P&L."),
        new("Staff Accountant", "FIN", "Mid-Level", 48000m, Roles.Staff, "General (9:00 AM - 6:00 PM)", "Performs daily cashier reconciliation, folios, and banking records."),

        // HR
        new("HR Manager", "HR", "Management", 62000m, Roles.Admin, "General (9:00 AM - 6:00 PM)", "Oversees employee hiring, payroll verification, shift compliance, and HR records."),
        new("HR Coordinator", "HR", "Mid-Level", 38000m, Roles.Staff, "General (9:00 AM - 6:00 PM)", "Supports staff onboarding, shift scheduling, and personnel documentation."),

        // Admin & IT
        new("IT Systems Specialist", "ADM", "Senior", 58000m, Roles.Admin, "General (9:00 AM - 6:00 PM)", "Maintains PMS software, guest WiFi, access policies, and server uptime."),

        // Executive Management
        new("General Manager", "MGT", "Executive", 140000m, Roles.Admin, "General (9:00 AM - 6:00 PM)", "Directs overall hotel strategy, department heads, and guest satisfaction.")
    ];

    public static async Task SeedAsync(
        RoleManager<IdentityRole> roleManager,
        UserManager<ApplicationUser>? userManager = null,
        ApplicationDbContext? dbContext = null)
    {
        // 1. Ensure strictly the 8 canonical roles exist
        foreach (var role in Roles.SystemRoles)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                var result = await roleManager.CreateAsync(new IdentityRole(role));
                if (!result.Succeeded)
                {
                    throw new Exception($"Failed to create role '{role}'.");
                }
            }
        }

        // 2. Migrate legacy role names ("FrontDesk", "HotelService", "Restaurant") to *Manager roles
        if (userManager != null)
        {
            foreach (var (legacyRole, managerRole) in Roles.LegacyRoleMap)
            {
                if (!await roleManager.RoleExistsAsync(legacyRole)) continue;

                var usersInLegacy = (await userManager.GetUsersInRoleAsync(legacyRole)).ToList();
                foreach (var u in usersInLegacy)
                {
                    if (!await userManager.IsInRoleAsync(u, managerRole))
                    {
                        await userManager.AddToRoleAsync(u, managerRole);
                    }
                    await userManager.RemoveFromRoleAsync(u, legacyRole);
                }

                var roleEntity = await roleManager.FindByNameAsync(legacyRole);
                if (roleEntity != null)
                {
                    var remaining = await userManager.GetUsersInRoleAsync(legacyRole);
                    if (remaining.Count == 0)
                    {
                        await roleManager.DeleteAsync(roleEntity);
                    }
                }
            }
        }

        // 3. Enforce "nothing more, nothing less": purge any non-canonical/custom roles
        var allRoles = await roleManager.Roles.ToListAsync();
        foreach (var roleEntity in allRoles)
        {
            var roleName = roleEntity.Name ?? string.Empty;
            if (Roles.IsCanonicalRole(roleName)) continue;

            if (userManager != null)
            {
                var usersInExtraRole = (await userManager.GetUsersInRoleAsync(roleName)).ToList();
                foreach (var u in usersInExtraRole)
                {
                    await userManager.RemoveFromRoleAsync(u, roleName);
                    var remainingRoles = await userManager.GetRolesAsync(u);
                    if (remainingRoles.Count == 0)
                    {
                        var isStaff = u.DepartmentId != null ||
                                      (dbContext != null && await dbContext.StaffMembers.AnyAsync(s => s.UserId == u.Id));
                        await userManager.AddToRoleAsync(u, isStaff ? Roles.Staff : Roles.Guest);
                    }
                }
            }

            await roleManager.DeleteAsync(roleEntity);
        }

        if (dbContext == null) return;

        // 4. Seed & consolidate canonical departments (merging legacy FD/HK/FB into FDO/HKP/FNB if duplicates exist)
        await EnsureCanonicalDepartmentsAsync(dbContext);

        // 5. Seed baseline designations cleanly per canonical department
        await EnsureCanonicalDesignationsAsync(dbContext);
    }

    private static async Task EnsureCanonicalDepartmentsAsync(ApplicationDbContext dbContext)
    {
        var allDepts = await dbContext.Departments.ToListAsync();

        foreach (var spec in CanonicalDepartments)
        {
            var canonical = allDepts.FirstOrDefault(d => string.Equals(d.Code, spec.Code, StringComparison.OrdinalIgnoreCase));
            var legacyMatches = allDepts
                .Where(d => spec.LegacyCodes.Any(lc => string.Equals(d.Code, lc, StringComparison.OrdinalIgnoreCase)))
                .ToList();

            if (canonical is null && legacyMatches.Count > 0)
            {
                // Promote first legacy match in-place to the canonical code
                canonical = legacyMatches[0];
                canonical.Code = spec.Code;
                canonical.ScopeKey = spec.ScopeKey;
                if (string.IsNullOrWhiteSpace(canonical.Description)) canonical.Description = spec.Description;
                if (string.IsNullOrWhiteSpace(canonical.Location)) canonical.Location = spec.Location;
                if (string.IsNullOrWhiteSpace(canonical.Email)) canonical.Email = spec.Email;
                if (string.IsNullOrWhiteSpace(canonical.Phone)) canonical.Phone = spec.Phone;
                canonical.Budget ??= spec.Budget;
                canonical.UpdatedAt = DateTime.UtcNow;
                legacyMatches.RemoveAt(0);
            }
            else if (canonical is null)
            {
                canonical = new Department
                {
                    Name = spec.Name,
                    Code = spec.Code,
                    ScopeKey = spec.ScopeKey,
                    Description = spec.Description,
                    Location = spec.Location,
                    Email = spec.Email,
                    Phone = spec.Phone,
                    Budget = spec.Budget,
                    IsActive = true,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                };
                dbContext.Departments.Add(canonical);
                allDepts.Add(canonical);
            }
            else
            {
                if (string.IsNullOrWhiteSpace(canonical.ScopeKey) || canonical.ScopeKey == DepartmentScopes.General)
                {
                    canonical.ScopeKey = spec.ScopeKey;
                }
                if (string.IsNullOrWhiteSpace(canonical.Email)) canonical.Email = spec.Email;
                if (string.IsNullOrWhiteSpace(canonical.Phone)) canonical.Phone = spec.Phone;
                if (string.IsNullOrWhiteSpace(canonical.Location)) canonical.Location = spec.Location;
                canonical.Budget ??= spec.Budget;
            }

            if (legacyMatches.Count > 0)
            {
                await dbContext.SaveChangesAsync();
                foreach (var dup in legacyMatches)
                {
                    await MergeDepartmentReferencesAsync(dbContext, dup, canonical);
                    allDepts.Remove(dup);
                }
            }
        }

        // Backfill ScopeKey on any remaining custom departments
        foreach (var dept in allDepts)
        {
            if (string.IsNullOrWhiteSpace(dept.ScopeKey))
            {
                dept.ScopeKey = DepartmentScopes.Normalize(dept.Name);
            }
        }

        await dbContext.SaveChangesAsync();
    }

    private static async Task MergeDepartmentReferencesAsync(
        ApplicationDbContext dbContext,
        Department source,
        Department target)
    {
        if (string.IsNullOrWhiteSpace(target.HeadStaffId) && !string.IsNullOrWhiteSpace(source.HeadStaffId))
        {
            target.HeadStaffId = source.HeadStaffId;
        }
        if (string.IsNullOrWhiteSpace(target.HeadOfDepartment) && !string.IsNullOrWhiteSpace(source.HeadOfDepartment))
        {
            target.HeadOfDepartment = source.HeadOfDepartment;
        }
        if (target.Budget is null && source.Budget.HasValue)
        {
            target.Budget = source.Budget;
        }

        await dbContext.StaffMembers
            .Where(s => s.DepartmentId == source.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.DepartmentId, target.Id));

        await dbContext.Designations
            .Where(dg => dg.DepartmentId == source.Id)
            .ExecuteUpdateAsync(dg => dg.SetProperty(x => x.DepartmentId, target.Id));

        await dbContext.Users
            .Where(u => u.DepartmentId == source.Id)
            .ExecuteUpdateAsync(u => u.SetProperty(x => x.DepartmentId, target.Id));

        await dbContext.StaffTasks
            .Where(t => t.DepartmentId == source.Id)
            .ExecuteUpdateAsync(t => t.SetProperty(x => x.DepartmentId, target.Id));

        await dbContext.InventoryItems
            .Where(i => i.DepartmentId == source.Id)
            .ExecuteUpdateAsync(i => i.SetProperty(x => x.DepartmentId, target.Id));

        await dbContext.FundRequests
            .Where(f => f.DepartmentId == source.Id)
            .ExecuteUpdateAsync(f => f.SetProperty(x => x.DepartmentId, target.Id));

        await dbContext.FinanceTransactions
            .Where(ft => ft.DepartmentId == source.Id)
            .ExecuteUpdateAsync(ft => ft.SetProperty(x => x.DepartmentId, target.Id));

        dbContext.Departments.Remove(source);
        await dbContext.SaveChangesAsync();
    }

    private static async Task EnsureCanonicalDesignationsAsync(ApplicationDbContext dbContext)
    {
        var deptByCode = await dbContext.Departments
            .ToDictionaryAsync(d => d.Code.ToUpper(), d => d);

        var existingDesignations = await dbContext.Designations.ToListAsync();
        bool changed = false;

        foreach (var spec in CanonicalDesignations)
        {
            if (!deptByCode.TryGetValue(spec.DepartmentCode.ToUpper(), out var dept)) continue;

            var existing = existingDesignations.FirstOrDefault(dg =>
                string.Equals(dg.Title, spec.Title, StringComparison.OrdinalIgnoreCase));

            if (existing is null)
            {
                var created = new Designation
                {
                    Title = spec.Title,
                    DepartmentId = dept.Id,
                    Level = spec.Level,
                    BaseSalary = spec.BaseSalary,
                    DefaultRole = spec.DefaultRole,
                    DefaultShift = spec.DefaultShift,
                    Description = spec.Description,
                    IsActive = true,
                    CreatedAt = DateTime.UtcNow
                };
                dbContext.Designations.Add(created);
                existingDesignations.Add(created);
                changed = true;
            }
            else
            {
                if (string.IsNullOrWhiteSpace(existing.DepartmentId))
                {
                    existing.DepartmentId = dept.Id;
                    changed = true;
                }
                if (string.IsNullOrWhiteSpace(existing.DefaultRole) ||
                    (existing.DefaultRole == Roles.Staff && spec.DefaultRole != Roles.Staff))
                {
                    existing.DefaultRole = spec.DefaultRole;
                    changed = true;
                }
                if (string.IsNullOrWhiteSpace(existing.DefaultShift))
                {
                    existing.DefaultShift = spec.DefaultShift;
                    changed = true;
                }
            }
        }

        if (changed)
        {
            await dbContext.SaveChangesAsync();
        }

        // 5. Ensure default VIP & Loyalty Program Config exists in SystemSettings and backfill missing MembershipNumbers
        var loyaltySetting = await dbContext.SystemSettings
            .FirstOrDefaultAsync(s => s.Key == "LoyaltyProgramConfig");

        if (loyaltySetting is null)
        {
            dbContext.SystemSettings.Add(new SystemSetting
            {
                Key = "LoyaltyProgramConfig",
                Value = JsonSerializer.Serialize(
                    LoyaltyService.CreateDefaultProgramSettings(),
                    HotelSettingsService.JsonOptions),
                UpdatedAt = DateTime.UtcNow
            });
            await dbContext.SaveChangesAsync();
        }

        var unnumberedProfiles = await dbContext.UserProfiles
            .Where(p => string.IsNullOrWhiteSpace(p.MembershipNumber))
            .ToListAsync();

        if (unnumberedProfiles.Count > 0)
        {
            foreach (var profile in unnumberedProfiles)
            {
                profile.MembershipNumber = $"VEL-LOY-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";
                if (profile.LifetimePoints < profile.LoyaltyPoints)
                {
                    profile.LifetimePoints = profile.LoyaltyPoints;
                }
            }
            await dbContext.SaveChangesAsync();
        }
    }
}
