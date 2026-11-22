using Microsoft.AspNetCore.SignalR;

namespace Hotel_Management_System_Backend_dotNet.Hubs
{
    public class DashboardHub : Hub
    {
        public const string GroupName = "DashboardSubscribers";

        public async Task JoinDashboard()
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, GroupName);
        }

        public async Task LeaveDashboard()
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, GroupName);
        }

        public override async Task OnConnectedAsync()
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, GroupName);
            await base.OnConnectedAsync();
        }

        public override async Task OnDisconnectedAsync(Exception? exception)
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, GroupName);
            await base.OnDisconnectedAsync(exception);
        }
    }
}
