namespace Hotel_Management_System_Backend_dotNet.Data.Configurations;

public class VapidSettings
{
    public string Subject { get; set; } = "mailto:concierge@hotelvelora.com";
    public string PublicKey { get; set; } = string.Empty;
    public string PrivateKey { get; set; } = string.Empty;
}
