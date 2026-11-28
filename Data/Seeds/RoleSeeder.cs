using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Entities.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Data.Seeds;

public static class RoleSeeder
{
    public static async Task SeedAsync(
        RoleManager<IdentityRole> roleManager,
        UserManager<ApplicationUser>? userManager = null,
        ApplicationDbContext? dbContext = null)
    {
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

        // Migrate any existing users in legacy role names ("FrontDesk", "HotelService", "Restaurant")
        // to the transparent *Manager role names cleanly on startup.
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

        // Ensure core hotel departments exist so role/department assignments never fail cleanly
        if (dbContext != null)
        {
            var baselineDepartments = new (string Name, string Code, string Description, string Location)[]
            {
                ("Management", "MGT", "Executive leadership & administration", "Executive Floor"),
                ("Front Desk", "FDO", "Front office reception, reservations & concierge", "Main Lobby"),
                ("Housekeeping", "HKP", "Room attendants, laundry & lost and found", "Service Wing"),
                ("Maintenance", "MNT", "Facility engineering & technical repairs", "Basement & Utility"),
                ("Restaurant & F&B", "FNB", "In-room dining, kitchen & restaurant operations", "Level 1 Restaurant"),
                ("Finance & Accounting", "FIN", "Accounting, payroll & department budget approvals", "Admin Office"),
            };

            var existingCodes = await dbContext.Departments
                .Select(d => d.Code.ToUpper())
                .ToListAsync();

            var toAdd = new List<Department>();
            foreach (var (name, code, desc, loc) in baselineDepartments)
            {
                if (!existingCodes.Contains(code))
                {
                    toAdd.Add(new Department
                    {
                        Name = name,
                        Code = code,
                        Description = desc,
                        Location = loc,
                        IsActive = true,
                        CreatedAt = DateTime.UtcNow,
                        UpdatedAt = DateTime.UtcNow
                    });
                }
            }

            if (toAdd.Count > 0)
            {
                await dbContext.Departments.AddRangeAsync(toAdd);
                await dbContext.SaveChangesAsync();
            }
        }
    }
}