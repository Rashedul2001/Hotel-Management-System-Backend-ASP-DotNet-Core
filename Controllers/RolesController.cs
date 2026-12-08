using Hotel_Management_System_Backend_dotNet.DTOs.Role;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Entities.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Controllers
{
    [Route("api/roles")]
    [ApiController]
    [Authorize(Policy = "AdminOnly")]
    public class RolesController(
        RoleManager<IdentityRole> roleManager,
        UserManager<ApplicationUser> userManager) : ControllerBase
    {
        private readonly RoleManager<IdentityRole> _roleManager = roleManager;
        private readonly UserManager<ApplicationUser> _userManager = userManager;

        // GET: api/roles
        [HttpGet]
        public async Task<IActionResult> GetRoles()
        {
            var canonicalSet = new HashSet<string>(Roles.SystemRoles, StringComparer.OrdinalIgnoreCase);
            var identityRoles = await _roleManager.Roles
                .Where(r => r.Name != null)
                .ToListAsync();

            var orderedRoles = identityRoles
                .Where(r => canonicalSet.Contains(r.Name!))
                .OrderBy(r => Array.FindIndex(Roles.SystemRoles, sr => string.Equals(sr, r.Name, StringComparison.OrdinalIgnoreCase)))
                .ToList();

            var result = new List<RoleDto>(orderedRoles.Count);

            foreach (var role in orderedRoles)
            {
                var roleName = Roles.NormalizeCanonicalRole(role.Name) ?? role.Name!;
                var usersInRole = await _userManager.GetUsersInRoleAsync(roleName);
                var (description, scopeSummary, capabilities) = GetRoleMetadata(roleName);

                result.Add(new RoleDto
                {
                    Id = role.Id,
                    Name = roleName,
                    Description = description,
                    ScopeSummary = scopeSummary,
                    Capabilities = capabilities,
                    IsSystem = true,
                    UsersCount = usersInRole.Count
                });
            }

            return Ok(result);
        }

        private static (string Description, string ScopeSummary, List<string> Capabilities) GetRoleMetadata(string roleName)
        {
            return roleName switch
            {
                Roles.SuperAdmin => (
                    "Full unrestricted system authority across all PMS modules, security policies, server logs, and SuperAdmin accounts.",
                    "Global (All Modules & Security)",
                    [
                        "Full Dashboard & Analytics",
                        "Users, Roles & SuperAdmin Governance",
                        "Staff, Departments & Designations CRUD",
                        "Server, Client & Audit Logs",
                        "All Operational & Finance Modules"
                    ]
                ),
                Roles.Admin => (
                    "Hotel administrator overseeing daily operations, HR directory, finance, rooms, offers, and staff accounts (excluding SuperAdmin).",
                    "Global Operations (Excludes SuperAdmin Accounts)",
                    [
                        "Executive Dashboard & System Settings",
                        "Staff, Departments & Designations CRUD",
                        "User Accounts & Non-SuperAdmin Role Assignment",
                        "Rooms, Rates, Gallery & Promotional Offers",
                        "Full Access Across All Department Queues"
                    ]
                ),
                Roles.FrontDeskManager => (
                    "Front Desk Manager supervising reservations, arrivals, departures, cashier drawer, guests, folios, and Front Desk staff.",
                    "Department Scope: FrontDesk",
                    [
                        "Front Desk Dashboard, Calendar & Walk-In Bookings",
                        "Arrivals Check-In, Check-Out & Room Transfers",
                        "Cashier Operations, Guest Folios & Billing",
                        "Guest Directory & Public Contact Inquiries",
                        "View Front Desk Staff & Assign Front Desk Tasks"
                    ]
                ),
                Roles.HotelServiceManager => (
                    "Hotel Service Manager overseeing housekeeping rooms, lost & found, maintenance work orders, and HotelService staff.",
                    "Department Scopes: Housekeeping & Maintenance",
                    [
                        "Housekeeping Dashboard, Inspections & Lost & Found",
                        "Maintenance Dashboard & Work Orders",
                        "HotelService Inventory & Fund Requests",
                        "View Housekeeping & Maintenance Staff",
                        "Assign Cleaning & Repair Tasks"
                    ]
                ),
                Roles.RestaurantManager => (
                    "Restaurant Manager overseeing dining menus, room service orders, kitchen stock, and F&B staff.",
                    "Department Scope: Restaurant",
                    [
                        "Restaurant Dashboard & Room Service Orders",
                        "Food Menu Catalog Management",
                        "Restaurant Inventory & Fund Requests",
                        "View Restaurant Staff & Assign Kitchen/F&B Tasks"
                    ]
                ),
                Roles.FinanceManager => (
                    "Finance Manager controlling income & expense ledgers, fund approvals, guest billing, revenue reports, and staff payroll.",
                    "Department Scope: Finance",
                    [
                        "Finance Dashboard & Income/Expense Ledgers",
                        "Approve & Disburse Department Fund Requests",
                        "Staff Payroll Processing & Salary History",
                        "Guest Billing Folios, Revenue & Reports",
                        "View Finance Department Staff"
                    ]
                ),
                Roles.Staff => (
                    "Operational hotel employee scoped strictly to their assigned department workspace, assigned tasks, and personal HR profile.",
                    "Department Scope: Assigned Department Only",
                    [
                        "Assigned Department Workspace (FrontDesk / Housekeeping / Maintenance / Restaurant)",
                        "Department Inventory Stock Views & Consumption",
                        "My Assigned Tasks & Status Updates",
                        "Personal Notifications & Self-Service Staff Profile"
                    ]
                ),
                Roles.Guest => (
                    "Public hotel guest account for browsing rooms, online reservations, in-room dining orders, invoices, and reviews.",
                    "Public Guest Portal Only",
                    [
                        "Online Room Search & Reservations",
                        "SSLCommerz Booking Payments & Cancellations",
                        "In-House Food Orders & Stay Reviews",
                        "Guest Profile & Preferences"
                    ]
                ),
                _ => ($"System role for {roleName}.", "Standard", [])
            };
        }
    }
}
