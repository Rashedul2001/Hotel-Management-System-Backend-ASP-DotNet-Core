namespace Hotel_Management_System_Backend_dotNet.Services.Interfaces;

public sealed class DirectDepartmentContactDto
{
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
}

public sealed class HotelSocialLinksDto
{
    public string Instagram { get; set; } = string.Empty;
    public string Facebook { get; set; } = string.Empty;
    public string Twitter { get; set; } = string.Empty;
    public string LinkedIn { get; set; } = string.Empty;
    public string YouTube { get; set; } = string.Empty;
}

public sealed class HotelSettingsSnapshot
{
    public string HotelName { get; set; } = "Hotel Velora";
    public string Tagline { get; set; } = "Luxury Sanctuary & Unrivaled Hospitality";
    public string Address { get; set; } = "Sobujbag, Savar Bus Stand, Savar, Dhaka, Bangladesh";
    public string Phone { get; set; } = "+880 1700-000000";
    public string Email { get; set; } = "concierge@hotelvelora.com";
    public string CheckInTime { get; set; } = "2:00 PM";
    public string CheckOutTime { get; set; } = "12:00 PM";
    public string Currency { get; set; } = "BDT";

    // Additional database-driven contact & operational details
    public string FrontDeskPhone { get; set; } = "+880 1700-000001";
    public string FrontDeskEmail { get; set; } = "frontdesk@velorahotels.com";
    public string PrivacyEmail { get; set; } = "privacy@velorahotels.com";
    public string SupportEmail { get; set; } = "staff@hotelvelora.com";
    public string FallbackGuestEmail { get; set; } = "guest@velorahotels.com";
    public string FallbackGuestPhone { get; set; } = "+880 1700-000000";
    public string FrontDeskHours { get; set; } = "Front Desk: 24 Hours / 7 Days";
    public string ConciergeHours { get; set; } = "Concierge: 7:00 AM – 10:00 PM";

    public List<DirectDepartmentContactDto> DirectDepartments { get; set; } = [];
    public HotelSocialLinksDto SocialLinks { get; set; } = new();
}

public interface IHotelSettingsService
{
    Task<HotelSettingsSnapshot> GetHotelSettingsAsync(CancellationToken cancellationToken = default);
}
