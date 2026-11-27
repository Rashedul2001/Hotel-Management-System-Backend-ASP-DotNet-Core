using System.Security.Claims;
using Hotel_Management_System_Backend_dotNet.Entities.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Hotel_Management_System_Backend_dotNet.Hubs
{
    public class DashboardHub : Hub
    {
        public const string GroupName = "DashboardSubscribers";
        public const string StaffGroup = "StaffNotifications";
        public const string GuestGroup = "GuestNotifications";

        public static string UserGroup(string userId) => $"User_{userId}";

        public async Task JoinDashboard()
        {
            if (IsStaff(Context.User))
            {
                await Groups.AddToGroupAsync(Context.ConnectionId, GroupName);
            }
        }

        public async Task LeaveDashboard()
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, GroupName);
        }

        public override async Task OnConnectedAsync()
        {
            var user = Context.User;
            var userId = user?.FindFirstValue(ClaimTypes.NameIdentifier);

            if (!string.IsNullOrWhiteSpace(userId))
            {
                await Groups.AddToGroupAsync(Context.ConnectionId, UserGroup(userId));
            }

            if (IsStaff(user))
            {
                await Groups.AddToGroupAsync(Context.ConnectionId, GroupName);
                await Groups.AddToGroupAsync(Context.ConnectionId, StaffGroup);
            }
            else if (!string.IsNullOrWhiteSpace(userId))
            {
                await Groups.AddToGroupAsync(Context.ConnectionId, GuestGroup);
            }

            await base.OnConnectedAsync();
        }

        public override async Task OnDisconnectedAsync(Exception? exception)
        {
            var userId = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!string.IsNullOrWhiteSpace(userId))
            {
                await Groups.RemoveFromGroupAsync(Context.ConnectionId, UserGroup(userId));
            }

            await Groups.RemoveFromGroupAsync(Context.ConnectionId, GroupName);
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, StaffGroup);
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, GuestGroup);
            await base.OnDisconnectedAsync(exception);
        }

        private static bool IsStaff(ClaimsPrincipal? user)
        {
            if (user?.Identity?.IsAuthenticated != true) return false;
            return user.IsInRole(Roles.SuperAdmin) ||
                   user.IsInRole(Roles.Admin) ||
                   user.IsInRole(Roles.FrontDesk) ||
                   user.IsInRole(Roles.HotelService) ||
                   user.IsInRole(Roles.Restaurant) ||
                   user.IsInRole(Roles.Staff);
        }
    }
}
