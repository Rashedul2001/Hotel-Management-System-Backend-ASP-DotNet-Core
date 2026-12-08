using System.Text.Json;
using Hotel_Management_System_Backend_dotNet.Common.Time;
using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Services.Implementations;

public sealed class HotelSettingsService(ApplicationDbContext dbContext) : IHotelSettingsService
{
    private readonly ApplicationDbContext _dbContext = dbContext;

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    public static List<DirectDepartmentContactDto> CreateDefaultDirectDepartments() =>
    [
        new DirectDepartmentContactDto
        {
            Title = "Front Desk & Support",
            Description = "Available 24/7 for guest assistance and check-in inquiries.",
            Phone = "+880 1700-000001",
            Email = "frontdesk@velorahotels.com"
        },
        new DirectDepartmentContactDto
        {
            Title = "Concierge Services",
            Description = "Airport transfers, local tours, and customized guest itineraries.",
            Phone = "+880 1700-000002",
            Email = "concierge@velorahotels.com"
        },
        new DirectDepartmentContactDto
        {
            Title = "Events & Catering",
            Description = "Dedicated team for corporate conferences, weddings, and private galas.",
            Phone = "+880 1700-000003",
            Email = "events@velorahotels.com"
        }
    ];

    public static HotelSocialLinksDto CreateDefaultSocialLinks() => new()
    {
        Instagram = "https://instagram.com",
        Facebook = "https://facebook.com",
        Twitter = "https://x.com",
        LinkedIn = "https://linkedin.com",
        YouTube = string.Empty
    };

    public async Task<HotelSettingsSnapshot> GetHotelSettingsAsync(CancellationToken cancellationToken = default)
    {
        var settings = await _dbContext.SystemSettings
            .AsNoTracking()
            .Where(s => s.Key.StartsWith("Hotel_"))
            .ToDictionaryAsync(s => s.Key, s => s.Value, cancellationToken);

        string GetValue(string key, string fallback) =>
            settings.TryGetValue(key, out var val) && !string.IsNullOrWhiteSpace(val) ? val.Trim() : fallback;

        var directDepartments = CreateDefaultDirectDepartments();
        if (settings.TryGetValue("Hotel_DirectDepartments", out var deptJson) && !string.IsNullOrWhiteSpace(deptJson))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<List<DirectDepartmentContactDto>>(deptJson, JsonOptions);
                if (parsed is not null)
                {
                    directDepartments = parsed
                        .Where(d => !string.IsNullOrWhiteSpace(d.Title) || !string.IsNullOrWhiteSpace(d.Email) || !string.IsNullOrWhiteSpace(d.Phone))
                        .Select(d => new DirectDepartmentContactDto
                        {
                            Title = d.Title?.Trim() ?? string.Empty,
                            Description = d.Description?.Trim() ?? string.Empty,
                            Phone = d.Phone?.Trim() ?? string.Empty,
                            Email = d.Email?.Trim() ?? string.Empty
                        })
                        .ToList();
                }
            }
            catch (JsonException)
            {
                // Preserve defaults if stored JSON is malformed
            }
        }

        var socialLinks = CreateDefaultSocialLinks();
        if (settings.TryGetValue("Hotel_SocialLinks", out var socialJson) && !string.IsNullOrWhiteSpace(socialJson))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<HotelSocialLinksDto>(socialJson, JsonOptions);
                if (parsed is not null)
                {
                    socialLinks = new HotelSocialLinksDto
                    {
                        Instagram = parsed.Instagram?.Trim() ?? string.Empty,
                        Facebook = parsed.Facebook?.Trim() ?? string.Empty,
                        Twitter = parsed.Twitter?.Trim() ?? string.Empty,
                        LinkedIn = parsed.LinkedIn?.Trim() ?? string.Empty,
                        YouTube = parsed.YouTube?.Trim() ?? string.Empty
                    };
                }
            }
            catch (JsonException)
            {
                // Preserve defaults if stored JSON is malformed
            }
        }

        var defaultPhone = GetValue("Hotel_Phone", "+880 1700-000000");

        return new HotelSettingsSnapshot
        {
            HotelName = GetValue("Hotel_Name", "Hotel Velora"),
            Tagline = GetValue("Hotel_Tagline", "Luxury Sanctuary & Unrivaled Hospitality"),
            Address = GetValue("Hotel_Address", "Sobujbag, Savar Bus Stand, Savar, Dhaka, Bangladesh"),
            Phone = defaultPhone,
            Email = GetValue("Hotel_Email", "concierge@hotelvelora.com"),
            CheckInTime = BdTimeHelper.NormalizeToBdAmPm(GetValue("Hotel_CheckInTime", "2:00 PM"), "2:00 PM"),
            CheckOutTime = BdTimeHelper.NormalizeToBdAmPm(GetValue("Hotel_CheckOutTime", "12:00 PM"), "12:00 PM"),
            Currency = GetValue("Hotel_Currency", "BDT"),
            FrontDeskPhone = GetValue("Hotel_FrontDeskPhone", "+880 1700-000001"),
            FrontDeskEmail = GetValue("Hotel_FrontDeskEmail", "frontdesk@velorahotels.com"),
            PrivacyEmail = GetValue("Hotel_PrivacyEmail", "privacy@velorahotels.com"),
            SupportEmail = GetValue("Hotel_SupportEmail", "staff@hotelvelora.com"),
            FallbackGuestEmail = GetValue("Hotel_FallbackGuestEmail", "guest@velorahotels.com"),
            FallbackGuestPhone = GetValue("Hotel_FallbackGuestPhone", defaultPhone),
            FrontDeskHours = GetValue("Hotel_FrontDeskHours", "Front Desk: 24 Hours / 7 Days"),
            ConciergeHours = GetValue("Hotel_ConciergeHours", "Concierge: 7:00 AM – 10:00 PM"),
            DirectDepartments = directDepartments,
            SocialLinks = socialLinks
        };
    }
}
