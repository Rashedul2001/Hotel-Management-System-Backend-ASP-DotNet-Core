namespace Hotel_Management_System_Backend_dotNet.DTOs.Role
{
    public class RoleDto
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }
        public string ScopeSummary { get; set; } = string.Empty;
        public List<string> Capabilities { get; set; } = new();
        public bool IsSystem { get; set; } = true;
        public int UsersCount { get; set; }
    }
}
