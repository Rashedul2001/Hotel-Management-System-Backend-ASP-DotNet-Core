using System.Text.Json.Serialization;

namespace Hotel_Management_System_Backend_dotNet.DTOs.Profile
{
    public sealed class ConnectedAccountsDto
    {
        [JsonPropertyName("google")]
        public bool Google { get; set; }

        [JsonPropertyName("facebook")]
        public bool Facebook { get; set; }

        [JsonPropertyName("linkedin")]
        public bool LinkedIn { get; set; }

        [JsonPropertyName("github")]
        public bool GitHub { get; set; }
    }

    public sealed class ConnectedAccountItemDto
    {
        public string Provider { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public bool Connected { get; set; }
        public bool CanDisconnect { get; set; }
    }
}
