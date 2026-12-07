using System.Text.Json;
using Hotel_Management_System_Backend_dotNet.Common.Constants;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Services.Implementations;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Data.MockData;

/// <summary>
/// Seeds foundational hotel catalog data: amenities, room types, bespoke 30-room inventory,
/// public hotel settings, gallery photography, restaurant menu across all categories, and promotional offers.
/// </summary>
public static class MockHotelCatalogSeeder
{
    private sealed record RoomBlueprint(
        int RoomNumber,
        string Name,
        string Category,
        int Floor,
        int Price,
        int Capacity,
        int BedCount,
        string BedType,
        int Size,
        bool IsFeatured,
        string Description,
        string[] ImageUrls,
        string[] AmenityNames
    );

    private static readonly string[] RoomPhotos =
    [
        "https://images.unsplash.com/photo-1590490360182-c33d57733427?auto=format&fit=crop&w=1400&q=85", // 0: Warm Suite
        "https://images.unsplash.com/photo-1582719478250-c89cae4dc85b?auto=format&fit=crop&w=1400&q=85", // 1: Resort Deluxe
        "https://images.unsplash.com/photo-1566073771259-6a8506099945?auto=format&fit=crop&w=1400&q=85", // 2: Exterior / Pool
        "https://images.unsplash.com/photo-1578683010236-d716f9a3f461?auto=format&fit=crop&w=1400&q=85", // 3: Spacious Bedroom
        "https://images.unsplash.com/photo-1618773928121-c32242e63f39?auto=format&fit=crop&w=1400&q=85", // 4: Executive King
        "https://images.unsplash.com/photo-1600607687920-4e2a09cf159d?auto=format&fit=crop&w=1600&q=85", // 5: Penthouse Deck
        "https://images.unsplash.com/photo-1611892440504-42a792e24d32?auto=format&fit=crop&w=1600&q=85", // 6: Presidential Interior
        "https://images.unsplash.com/photo-1631049307264-da0ec9d70304?auto=format&fit=crop&w=1400&q=85", // 7: Deluxe Cozy King
        "https://images.unsplash.com/photo-1564501049412-61c2a3083791?auto=format&fit=crop&w=1400&q=85", // 8: Terrace Lounge
        "https://images.unsplash.com/photo-1596394516093-501ba68a0ba6?auto=format&fit=crop&w=1400&q=85", // 9: Evening Lounge
        "https://images.unsplash.com/photo-1572331165267-854da2b10ccc?auto=format&fit=crop&w=1400&q=85", // 10: Infinity Pool
        "https://images.unsplash.com/photo-1540555700478-4be289fbecef?auto=format&fit=crop&w=1400&q=85", // 11: Spa Sanctuary
    ];

    public static async Task<List<Amenity>> SeedAmenitiesAsync(ApplicationDbContext context)
    {
        var existing = await context.Amenities.ToListAsync();
        if (existing.Count >= 10)
        {
            return existing;
        }

        string[] defaultAmenities =
        [
            "Free High-Speed WiFi",
            "Air Conditioning",
            "Flat-Screen Smart TV",
            "Mini Bar & Wine Cooler",
            "24/7 In-Room Dining",
            "Private Panoramic Balcony",
            "Digital In-Room Safe",
            "Fitness Center & Spa Access",
            "Artisanal Coffee & Tea Bar",
            "Unobstructed Ocean View"
        ];

        foreach (var name in defaultAmenities)
        {
            if (!existing.Any(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                var amenity = new Amenity { Name = name };
                context.Amenities.Add(amenity);
                existing.Add(amenity);
            }
        }

        await context.SaveChangesAsync();
        return existing;
    }

    public static async Task<List<RoomType>> SeedRoomTypesAsync(ApplicationDbContext context)
    {
        var existing = await context.RoomTypes.ToListAsync();
        if (existing.Count >= 6)
        {
            return existing;
        }

        RoomType[] defaultTypes =
        [
            new()
            {
                Name = RoomCategories.Standard,
                BasePrice = 8500,
                DefaultCapacity = 2,
                Description = "Elegantly appointed courtyard room with bespoke oak furnishings, plush bedding, workstation, and rain shower.",
                ImageUrl = RoomPhotos[0],
                CreatedAt = DateTime.UtcNow
            },
            new()
            {
                Name = RoomCategories.Deluxe,
                BasePrice = 14500,
                DefaultCapacity = 2,
                Description = "Sunlit floor plan featuring floor-to-ceiling balcony doors, sculpted marble bath, deep soaking tub, and twilight ambiance.",
                ImageUrl = RoomPhotos[1],
                CreatedAt = DateTime.UtcNow
            },
            new()
            {
                Name = RoomCategories.Family,
                BasePrice = 22000,
                DefaultCapacity = 4,
                Description = "Curated two-zone family residence offering generous twin + king sleeping quarters, lounge nook, and child-friendly patio.",
                ImageUrl = RoomPhotos[3],
                CreatedAt = DateTime.UtcNow
            },
            new()
            {
                Name = RoomCategories.Executive,
                BasePrice = 29000,
                DefaultCapacity = 2,
                Description = "Built for business travelers: dedicated ergonomic studio, gigabit fiber connectivity, espresso station, and VIP lounge access.",
                ImageUrl = RoomPhotos[4],
                CreatedAt = DateTime.UtcNow
            },
            new()
            {
                Name = RoomCategories.Suite,
                BasePrice = 34000,
                DefaultCapacity = 3,
                Description = "Opulent one-bedroom sanctuary with separated parlor lounge, wet bar, skyline terrace, and dedicated concierge service.",
                ImageUrl = RoomPhotos[6],
                CreatedAt = DateTime.UtcNow
            },
            new()
            {
                Name = RoomCategories.Penthouse,
                BasePrice = 48000,
                DefaultCapacity = 4,
                Description = "Crown-floor architectural residence featuring wrap-around sunset veranda, private dining table, and 24-hour butler service.",
                ImageUrl = RoomPhotos[5],
                CreatedAt = DateTime.UtcNow
            }
        ];

        foreach (var type in defaultTypes)
        {
            if (!existing.Any(t => string.Equals(t.Name, type.Name, StringComparison.OrdinalIgnoreCase)))
            {
                context.RoomTypes.Add(type);
                existing.Add(type);
            }
        }

        await context.SaveChangesAsync();
        return existing;
    }

    public static async Task SeedHotelSettingsAsync(ApplicationDbContext context)
    {
        var existing = await context.SystemSettings.ToDictionaryAsync(s => s.Key, s => s);
        var now = DateTime.UtcNow;

        async Task UpsertIfMissingAsync(string key, string value)
        {
            if (!existing.TryGetValue(key, out var row))
            {
                var setting = new SystemSetting { Key = key, Value = value, UpdatedAt = now };
                context.SystemSettings.Add(setting);
                existing[key] = setting;
            }
            else if (string.IsNullOrWhiteSpace(row.Value))
            {
                row.Value = value;
                row.UpdatedAt = now;
            }
            await Task.CompletedTask;
        }

        await UpsertIfMissingAsync("Hotel_Name", "Hotel Velora");
        await UpsertIfMissingAsync("Hotel_Tagline", "Refined Stays, Thoughtfully Designed");
        await UpsertIfMissingAsync("Hotel_Address", "Sobujbag, Savar Bus Stand, Savar, Dhaka, Bangladesh");
        await UpsertIfMissingAsync("Hotel_Phone", "+880 1711-000100");
        await UpsertIfMissingAsync("Hotel_Email", "concierge@velora.com");
        await UpsertIfMissingAsync("Hotel_CheckInTime", "2:00 PM");
        await UpsertIfMissingAsync("Hotel_CheckOutTime", "12:00 PM");
        await UpsertIfMissingAsync("Hotel_Currency", "BDT");
        await UpsertIfMissingAsync("Hotel_FrontDeskPhone", "+880 1711-000101");
        await UpsertIfMissingAsync("Hotel_FrontDeskEmail", "frontdesk@velora.com");
        await UpsertIfMissingAsync("Hotel_PrivacyEmail", "privacy@velora.com");
        await UpsertIfMissingAsync("Hotel_SupportEmail", "support@velora.com");
        await UpsertIfMissingAsync("Hotel_FallbackGuestEmail", "guest@velora.com");
        await UpsertIfMissingAsync("Hotel_FallbackGuestPhone", "+880 1711-000999");
        await UpsertIfMissingAsync("Hotel_FrontDeskHours", "Front Desk: 24 Hours / 7 Days (BST)");
        await UpsertIfMissingAsync("Hotel_ConciergeHours", "Concierge & Bell Desk: 7:00 AM – 11:00 PM (BST)");

        var directDepts = new List<DirectDepartmentContactDto>
        {
            new()
            {
                Title = "Front Desk & Reservations",
                Description = "24/7 check-in/out desk, express arrivals, room upgrades, and airport transfers.",
                Phone = "+880 1711-000101",
                Email = "frontdesk@velora.com"
            },
            new()
            {
                Title = "Housekeeping & Guest Comfort",
                Description = "Extra linen requests, turndown service, laundry pickup, and lost & found.",
                Phone = "+880 1711-000102",
                Email = "housekeeping@velora.com"
            },
            new()
            {
                Title = "The Velora Bistro & In-Room Dining",
                Description = "Curated seasonal dining, banquet inquiries, and private celebrations.",
                Phone = "+880 1711-000104",
                Email = "dining@velora.com"
            }
        };

        await UpsertIfMissingAsync(
            "Hotel_DirectDepartments",
            JsonSerializer.Serialize(directDepts, HotelSettingsService.JsonOptions));

        var socialLinks = new HotelSocialLinksDto
        {
            Instagram = "https://instagram.com/hotelvelora",
            Facebook = "https://facebook.com/hotelvelora",
            Twitter = "https://x.com/hotelvelora",
            LinkedIn = "https://linkedin.com/company/hotel-velora",
            YouTube = "https://youtube.com/@hotelvelora"
        };

        await UpsertIfMissingAsync(
            "Hotel_SocialLinks",
            JsonSerializer.Serialize(socialLinks, HotelSettingsService.JsonOptions));

        await context.SaveChangesAsync();
    }

    public static async Task<List<Room>> SeedRoomsCatalogAsync(
        ApplicationDbContext context,
        List<RoomType> roomTypes,
        List<Amenity> amenities)
    {
        var existing = await context.Rooms
            .Include(r => r.Images)
            .Include(r => r.Amenities)
            .ToListAsync();

        if (existing.Count >= 30)
        {
            return existing;
        }

        var amenityByName = amenities.ToDictionary(a => a.Name, a => a, StringComparer.OrdinalIgnoreCase);

        Amenity[] PickAmenities(params string[] names)
        {
            var matched = names
                .Where(n => amenityByName.ContainsKey(n))
                .Select(n => amenityByName[n])
                .ToList();
            return matched.Count > 0 ? matched.ToArray() : amenities.Take(4).ToArray();
        }

        string[] core = ["Free High-Speed WiFi", "Air Conditioning", "Flat-Screen Smart TV", "Digital In-Room Safe"];
        string[] plusCoffee = [.. core, "Artisanal Coffee & Tea Bar", "24/7 In-Room Dining"];
        string[] luxury = [.. plusCoffee, "Mini Bar & Wine Cooler", "Private Panoramic Balcony", "Fitness Center & Spa Access"];
        string[] penthouseSet = [.. luxury, "Unobstructed Ocean View"];

        List<RoomBlueprint> blueprints =
        [
            // Floor 1: Standard (101 - 105)
            new(101, "Courtyard Standard Sanctuary", RoomCategories.Standard, 1, 8500, 2, 1, "Queen", 34, true,
                "Calm first-floor sanctuary overlooking landscaped jasmine gardens with bespoke oak trim and acoustic glazing.",
                [RoomPhotos[0], RoomPhotos[7], RoomPhotos[8]], core),
            new(102, "Terrace Garden Queen", RoomCategories.Standard, 1, 8800, 2, 1, "Queen", 36, false,
                "Bright standard queen room featuring curated botanical prints, work desk, and rain-head walk-in shower.",
                [RoomPhotos[7], RoomPhotos[0], RoomPhotos[2]], [.. core, "Artisanal Coffee & Tea Bar"]),
            new(103, "Breeze Courtyard Twin", RoomCategories.Standard, 1, 9200, 2, 2, "Single", 38, false,
                "Twin-bedded accommodation tailored for companions or business colleagues seeking restful comfort and quiet privacy.",
                [RoomPhotos[3], RoomPhotos[7], RoomPhotos[9]], core),
            new(104, "Atrium Classic Queen", RoomCategories.Standard, 1, 8600, 2, 1, "Queen", 34, false,
                "Positioned moments from the grand atrium with plush goose-down pillows and smart bedside climate control.",
                [RoomPhotos[0], RoomPhotos[1], RoomPhotos[8]], [.. core, "24/7 In-Room Dining"]),
            new(105, "Palm Walk Standard Double", RoomCategories.Standard, 1, 8900, 2, 1, "Double", 35, false,
                "Sun-dappled courtyard double with crafted rattan accents, cotton percale sheets, and artisanal tea tray.",
                [RoomPhotos[7], RoomPhotos[3], RoomPhotos[10]], core),

            // Floor 2: Deluxe (201 - 205)
            new(201, "Emerald Horizon Deluxe King", RoomCategories.Deluxe, 2, 14500, 2, 1, "King", 48, true,
                "Spacious second-floor deluxe residence anchored by a king bed, sculpted marble bathroom, and private glass balcony.",
                [RoomPhotos[1], RoomPhotos[7], RoomPhotos[8]], luxury),
            new(202, "Sunset Marble Deluxe", RoomCategories.Deluxe, 2, 15200, 2, 1, "King", 50, false,
                "Warm evening lighting pairs with Italian marble stonework, a deep soaking tub, and curated wine minibar.",
                [RoomPhotos[7], RoomPhotos[1], RoomPhotos[11]], luxury),
            new(203, "Veranda Deluxe Queen", RoomCategories.Deluxe, 2, 14200, 2, 1, "Queen", 46, false,
                "Oversized veranda seating overlooking the pool deck paired with organic bath amenities and 24-hour dining access.",
                [RoomPhotos[8], RoomPhotos[1], RoomPhotos[10]], plusCoffee),
            new(204, "Velora Signature Deluxe", RoomCategories.Deluxe, 2, 15800, 3, 2, "Double", 52, false,
                "Double-deluxe sanctuary with lounge banquette and panoramic sliding windows opening toward the resort promenade.",
                [RoomPhotos[1], RoomPhotos[3], RoomPhotos[9]], luxury),
            new(205, "Lagoon Breeze Deluxe", RoomCategories.Deluxe, 2, 15500, 2, 1, "King", 49, false,
                "Effortlessly refined guestroom with custom walnut millwork, velvet armchairs, and rainfall shower suite.",
                [RoomPhotos[7], RoomPhotos[8], RoomPhotos[11]], luxury),

            // Floor 3: Family (301 - 305)
            new(301, "Velora Grand Family Residence", RoomCategories.Family, 3, 22500, 4, 2, "Queen", 74, true,
                "Thoughtfully zoned two-bedroom layout with central entertainment parlor, kid-safe balcony, and twin vanity bath.",
                [RoomPhotos[3], RoomPhotos[1], RoomPhotos[8]], luxury),
            new(302, "Heritage Courtyard Family Suite", RoomCategories.Family, 3, 21800, 4, 3, "Double", 70, false,
                "Flexible bedding arrangement with connecting nook, dining banquette, and complimentary welcome pastries on arrival.",
                [RoomPhotos[0], RoomPhotos[3], RoomPhotos[7]], luxury),
            new(303, "Poolside Family Corner Room", RoomCategories.Family, 3, 23200, 4, 2, "Queen", 76, false,
                "Corner aspect flooding the living room with daylight, equipped with Smart TV casting and extra luggage dressing area.",
                [RoomPhotos[1], RoomPhotos[10], RoomPhotos[3]], luxury),
            new(304, "Garden Vista Quad Room", RoomCategories.Family, 3, 21000, 4, 2, "Double", 68, false,
                "Warm family retreat situated steps from elevator access, featuring dedicated snack fridge and blackout drapes.",
                [RoomPhotos[3], RoomPhotos[7], RoomPhotos[2]], plusCoffee),
            new(305, "Botanical Terrace Family Suite", RoomCategories.Family, 3, 24000, 5, 3, "King", 82, false,
                "Expanded multi-generational floor plan pairing one master king wing with a separate twin sanctuary.",
                [RoomPhotos[6], RoomPhotos[3], RoomPhotos[8]], luxury),

            // Floor 4: Executive (401 - 405)
            new(401, "Skyline Executive Studio", RoomCategories.Executive, 4, 29000, 2, 1, "King", 62, true,
                "High-floor corporate retreat boasting an ergonomic walnut desk, conference display, and complimentary garment pressing.",
                [RoomPhotos[4], RoomPhotos[9], RoomPhotos[6]], luxury),
            new(402, "Boardroom Executive King", RoomCategories.Executive, 4, 30500, 2, 1, "King", 64, false,
                "Private meeting alcove for four guests inside a tranquil soundproofed king studio with espresso bar.",
                [RoomPhotos[4], RoomPhotos[6], RoomPhotos[8]], penthouseSet),
            new(403, "Ambassador Business Corner", RoomCategories.Executive, 4, 29500, 2, 1, "King", 65, false,
                "Dual-aspect cityscape views, dedicated encrypted VLAN WiFi, and evening turndown tea service.",
                [RoomPhotos[9], RoomPhotos[4], RoomPhotos[7]], luxury),
            new(404, "Diplomat Lounge Room", RoomCategories.Executive, 4, 31000, 2, 1, "King", 66, false,
                "Created for extended diplomatic and executive stays with walk-in wardrobe and concierge lounge access.",
                [RoomPhotos[4], RoomPhotos[1], RoomPhotos[11]], penthouseSet),
            new(405, "Horizon Executive Residence", RoomCategories.Executive, 4, 28500, 2, 1, "Queen", 58, false,
                "Tailored upper-tier studio balancing peaceful sleep ergonomics with private work-from-anywhere infrastructure.",
                [RoomPhotos[4], RoomPhotos[0], RoomPhotos[8]], luxury),

            // Floor 5: Suite (501 - 505)
            new(501, "Velora Royal Sovereign Suite", RoomCategories.Suite, 5, 35000, 3, 1, "King", 88, true,
                "Signature fifth-floor suite showcasing a private living salon, curated bar pantry, marble soaking bath, and city terrace.",
                [RoomPhotos[6], RoomPhotos[0], RoomPhotos[9]], penthouseSet),
            new(502, "Pearl Moonlit Suite", RoomCategories.Suite, 5, 34000, 3, 1, "King", 85, false,
                "Soft alabaster finishes and floor-to-ceiling sheer drapes frame a tranquil bedroom separate from the formal sitting room.",
                [RoomPhotos[6], RoomPhotos[1], RoomPhotos[11]], penthouseSet),
            new(503, "Imperial Parlor Suite", RoomCategories.Suite, 5, 36500, 4, 2, "King", 92, false,
                "Designed for refined entertaining with four-seat dining table, guest powder room, and private wellness spa privileges.",
                [RoomPhotos[0], RoomPhotos[6], RoomPhotos[8]], penthouseSet),
            new(504, "Serenity Honeymoon Suite", RoomCategories.Suite, 5, 35500, 2, 1, "King", 84, false,
                "Romantic high-floor hideaway featuring canopy king bedding, dual rain showers, and candlelit sunset veranda.",
                [RoomPhotos[6], RoomPhotos[7], RoomPhotos[10]], penthouseSet),
            new(505, "Velora Crescent Corner Suite", RoomCategories.Suite, 5, 34500, 3, 1, "King", 86, false,
                "Panoramic wrap-around corner glazing showcasing dramatic Dhaka sunset horizons and bespoke velvet lounge seating.",
                [RoomPhotos[9], RoomPhotos[6], RoomPhotos[1]], penthouseSet),

            // Floor 6: Penthouse (601 - 605)
            new(601, "The Crown Presidential Penthouse", RoomCategories.Penthouse, 6, 49500, 4, 2, "King", 138, true,
                "Pinnacle luxury atop Hotel Velora: panoramic rooftop veranda, formal dining parlor, spa bath, and 24-hour personal butler.",
                [RoomPhotos[5], RoomPhotos[6], RoomPhotos[10]], penthouseSet),
            new(602, "Celestial Sky Villa", RoomCategories.Penthouse, 6, 48000, 4, 2, "King", 125, false,
                "Open-air sky deck with loungers, private bar cellar, bespoke Bang & Olufsen acoustics, and VIP chauffeured pickup.",
                [RoomPhotos[5], RoomPhotos[8], RoomPhotos[11]], penthouseSet),
            new(603, "Velora Observatory Penthouse", RoomCategories.Penthouse, 6, 46500, 4, 2, "King", 120, false,
                "Uninterrupted sixth-floor glass pavilion flooded with golden natural light and designer architectural seating.",
                [RoomPhotos[5], RoomPhotos[4], RoomPhotos[9]], penthouseSet),
            new(604, "Sovereign Rooftop Residence", RoomCategories.Penthouse, 6, 48500, 4, 2, "King", 128, false,
                "Twin-suite rooftop residence uniting private board dining, wellness steam shower, and bespoke evening turndown rituals.",
                [RoomPhotos[6], RoomPhotos[5], RoomPhotos[2]], penthouseSet),
            new(605, "Aurora Sunset Penthouse", RoomCategories.Penthouse, 6, 47500, 4, 2, "King", 122, false,
                "West-facing sky residence undergoing seasonal teak veranda refinishing ahead of next month's diplomatic summit.",
                [RoomPhotos[5], RoomPhotos[7], RoomPhotos[8]], penthouseSet),
        ];

        var now = DateTime.UtcNow;
        var roomsToAdd = new List<Room>();

        foreach (var bp in blueprints)
        {
            if (existing.Any(r => r.RoomNumber == bp.RoomNumber))
                continue;

            var roomId = Guid.NewGuid();
            var room = new Room
            {
                Id = roomId,
                RoomNumber = bp.RoomNumber,
                Name = bp.Name,
                Category = bp.Category,
                Floor = bp.Floor,
                Status = Statuses.Available,
                IsFeatured = bp.IsFeatured,
                Price = bp.Price,
                Capacity = bp.Capacity,
                BedCount = bp.BedCount,
                BedType = bp.BedType,
                Size = bp.Size,
                Description = bp.Description,
                AverageRating = 0,
                TotalReviews = 0,
                CreatedAt = now.AddMonths(-6).AddDays(bp.Floor * 2),
                UpdatedAt = now,
                Amenities = PickAmenities(bp.AmenityNames).ToList(),
                Images = bp.ImageUrls.Select((url, idx) => new RoomImage
                {
                    ImageUrl = url,
                    PublicId = $"velora_catalog_{bp.RoomNumber}_{idx + 1}",
                    RoomId = roomId
                }).ToList()
            };

            roomsToAdd.Add(room);
            existing.Add(room);
        }

        if (roomsToAdd.Count > 0)
        {
            await context.Rooms.AddRangeAsync(roomsToAdd);
            await context.SaveChangesAsync();
        }

        return existing;
    }

    public static async Task SeedGalleryImagesAsync(ApplicationDbContext context)
    {
        if (await context.GalleryImages.CountAsync() >= 10)
        {
            return;
        }

        var now = DateTime.UtcNow;
        GalleryImage[] defaultImages =
        [
            new()
            {
                Title = "The Presidential Suite",
                Category = "Rooms",
                Description = "A spacious retreat designed with refined details, natural textures, and panoramic views.",
                ImageUrl = RoomPhotos[6],
                Featured = true,
                DisplayOrder = 1,
                CreatedAt = now.AddDays(-60)
            },
            new()
            {
                Title = "Velora Grand Lobby",
                Category = "Exterior",
                Description = "An elegant arrival experience surrounded by warm lighting and contemporary architecture.",
                ImageUrl = RoomPhotos[2],
                Featured = false,
                DisplayOrder = 2,
                CreatedAt = now.AddDays(-58)
            },
            new()
            {
                Title = "Deluxe King Sanctuary",
                Category = "Rooms",
                Description = "Thoughtfully designed accommodation for peaceful nights and relaxed mornings.",
                ImageUrl = RoomPhotos[7],
                Featured = false,
                DisplayOrder = 3,
                CreatedAt = now.AddDays(-55)
            },
            new()
            {
                Title = "Signature Bistro Dining",
                Category = "Dining",
                Description = "Seasonal cuisine and memorable evenings curated by Executive Chef Anton Rossi.",
                ImageUrl = "https://images.unsplash.com/photo-1414235077428-338989a2e8c0?auto=format&fit=crop&w=1400&q=85",
                Featured = false,
                DisplayOrder = 4,
                CreatedAt = now.AddDays(-50)
            },
            new()
            {
                Title = "Infinity Sky Pool",
                Category = "Wellness",
                Description = "A tranquil deck to unwind above the skyline while enjoying Velora service.",
                ImageUrl = RoomPhotos[10],
                Featured = false,
                DisplayOrder = 5,
                CreatedAt = now.AddDays(-45)
            },
            new()
            {
                Title = "Executive Horizon Studio",
                Category = "Rooms",
                Description = "A sophisticated studio combining focus ergonomics, privacy, and modern luxury.",
                ImageUrl = RoomPhotos[0],
                Featured = false,
                DisplayOrder = 6,
                CreatedAt = now.AddDays(-40)
            },
            new()
            {
                Title = "Rooftop Twilight Terrace",
                Category = "Experiences",
                Description = "Golden-hour panoramas and artisanal mocktails overlooking the horizon.",
                ImageUrl = "https://images.unsplash.com/photo-1518509562904-e7ef99cdcc86?auto=format&fit=crop&w=1400&q=85",
                Featured = false,
                DisplayOrder = 7,
                CreatedAt = now.AddDays(-35)
            },
            new()
            {
                Title = "Artisanal Morning Spread",
                Category = "Dining",
                Description = "Start the day with organic local harvests, warm pastries, and single-origin espresso.",
                ImageUrl = "https://images.unsplash.com/photo-1533089860892-a7c6f0a88666?auto=format&fit=crop&w=1400&q=85",
                Featured = false,
                DisplayOrder = 8,
                CreatedAt = now.AddDays(-30)
            },
            new()
            {
                Title = "Velora Spa Sanctuary",
                Category = "Wellness",
                Description = "A calm sanctuary dedicated to botanical restoration and mindful relaxation.",
                ImageUrl = RoomPhotos[11],
                Featured = false,
                DisplayOrder = 9,
                CreatedAt = now.AddDays(-25)
            },
            new()
            {
                Title = "Poolside Cabana Retreat",
                Category = "Experiences",
                Description = "Slow afternoons, shaded stone cabanas, and chilled refreshments.",
                ImageUrl = RoomPhotos[8],
                Featured = false,
                DisplayOrder = 10,
                CreatedAt = now.AddDays(-20)
            },
            new()
            {
                Title = "Hotel Velora Facade",
                Category = "Exterior",
                Description = "Warm limestone curves meet timeless Bengali hospitality.",
                ImageUrl = "https://images.unsplash.com/photo-1601918774946-25832a4be0d6?auto=format&fit=crop&w=1400&q=85",
                Featured = false,
                DisplayOrder = 11,
                CreatedAt = now.AddDays(-15)
            },
            new()
            {
                Title = "The Velvet Evening Lounge",
                Category = "Experiences",
                Description = "An inviting atrium setting for conversations, acoustic music, and evening tea.",
                ImageUrl = RoomPhotos[9],
                Featured = false,
                DisplayOrder = 12,
                CreatedAt = now.AddDays(-10)
            }
        ];

        foreach (var item in defaultImages)
        {
            if (!await context.GalleryImages.AnyAsync(g => g.Title == item.Title))
            {
                context.GalleryImages.Add(item);
            }
        }

        await context.SaveChangesAsync();
    }

    public static async Task<List<FoodItem>> SeedFoodItemsAsync(ApplicationDbContext context)
    {
        var existing = await context.FoodItems.ToListAsync();
        if (existing.Count >= 12)
        {
            return existing;
        }

        FoodItem[] menu =
        [
            new()
            {
                Name = "Continental Sunrise Breakfast",
                Description = "Warm butter croissants, seasonal tropical fruit, poached free-range eggs, preserves, and fresh Valencia orange juice.",
                Category = "Breakfast",
                Price = 1200m,
                ImageUrl = "https://images.unsplash.com/photo-1533089860892-a7c6f0a88666?auto=format&fit=crop&w=800&q=80",
                IsAvailable = true,
                IsVegetarian = false,
                IsSpicy = false,
                PreparationTimeMinutes = 20
            },
            new()
            {
                Name = "Belgian Waffles & Wild Berries",
                Description = "Golden Belgian waffles with organic maple drizzle, Madagascar vanilla chantilly, and wild berry compote.",
                Category = "Breakfast",
                Price = 850m,
                ImageUrl = "https://images.unsplash.com/photo-1562376552-0d160a2f238d?auto=format&fit=crop&w=800&q=80",
                IsAvailable = true,
                IsVegetarian = true,
                IsSpicy = false,
                PreparationTimeMinutes = 15
            },
            new()
            {
                Name = "Prime Wagyu Beef Burger",
                Description = "Chargrilled 200g Wagyu patty, aged cheddar, caramelized shallots, brioche bun, and house truffle aioli with crispy fries.",
                Category = "Main Courses",
                Price = 1650m,
                ImageUrl = "https://images.unsplash.com/photo-1568901346375-23c9450c58cd?auto=format&fit=crop&w=800&q=80",
                IsAvailable = true,
                IsVegetarian = false,
                IsSpicy = false,
                PreparationTimeMinutes = 25
            },
            new()
            {
                Name = "Pan-Seared Norwegian Salmon",
                Description = "Crispy-skin Atlantic salmon fillet glazed with lemon-dill butter over saffron risotto and charred young asparagus.",
                Category = "Main Courses",
                Price = 2400m,
                ImageUrl = "https://images.unsplash.com/photo-1467003909585-2f8a72700288?auto=format&fit=crop&w=800&q=80",
                IsAvailable = true,
                IsVegetarian = false,
                IsSpicy = false,
                PreparationTimeMinutes = 30
            },
            new()
            {
                Name = "Truffle Tagliatelle Pasta",
                Description = "Handmade egg tagliatelle ribbons tossed in black truffle butter, roasted porcini mushrooms, and aged Parmigiano.",
                Category = "Main Courses",
                Price = 1800m,
                ImageUrl = "https://images.unsplash.com/photo-1551183053-bf91a1d81141?auto=format&fit=crop&w=800&q=80",
                IsAvailable = true,
                IsVegetarian = true,
                IsSpicy = false,
                PreparationTimeMinutes = 20
            },
            new()
            {
                Name = "Spicy Thai Basil Chicken",
                Description = "Wok-seared chicken with bird's-eye chili, holy basil, roasted garlic, and steamed jasmine rice topped with a crispy egg.",
                Category = "Main Courses",
                Price = 1400m,
                ImageUrl = "https://images.unsplash.com/photo-1562967914-608f82629710?auto=format&fit=crop&w=800&q=80",
                IsAvailable = true,
                IsVegetarian = false,
                IsSpicy = true,
                PreparationTimeMinutes = 20
            },
            new()
            {
                Name = "Parmesan Truffle Fries",
                Description = "Twice-cooked hand-cut potatoes tossed in white truffle oil, rosemary sea salt, and aged parmesan.",
                Category = "Snacks",
                Price = 650m,
                ImageUrl = "https://images.unsplash.com/photo-1573080496219-bb080dd4f877?auto=format&fit=crop&w=800&q=80",
                IsAvailable = true,
                IsVegetarian = true,
                IsSpicy = false,
                PreparationTimeMinutes = 15
            },
            new()
            {
                Name = "Crispy Buffalo Wings & Ranch",
                Description = "Crispy glazed chicken wings tossed in tangy cayenne butter sauce with cool herb ranch dip.",
                Category = "Snacks",
                Price = 950m,
                ImageUrl = "https://images.unsplash.com/photo-1567620832903-9fc6debc209f?auto=format&fit=crop&w=800&q=80",
                IsAvailable = true,
                IsVegetarian = false,
                IsSpicy = true,
                PreparationTimeMinutes = 20
            },
            new()
            {
                Name = "Velora Bogura Heritage Mishti Doi",
                Description = "Slow-caramelized clay-pot sweet yogurt crafted daily in-house using heirloom dairy culture and palm jaggery.",
                Category = "Curd & Dairy",
                Price = 420m,
                ImageUrl = "https://images.unsplash.com/photo-1488477181946-6428a0291777?auto=format&fit=crop&w=800&q=80",
                IsAvailable = true,
                IsVegetarian = true,
                IsSpicy = false,
                PreparationTimeMinutes = 10
            },
            new()
            {
                Name = "Greek Yogurt & Pistachio Honey Bowl",
                Description = "Strained artisanal Greek yogurt layered with roasted Iranian pistachios, clover honey, and fresh figs.",
                Category = "Curd & Dairy",
                Price = 680m,
                ImageUrl = "https://images.unsplash.com/photo-1511690656952-34342bb7c2f2?auto=format&fit=crop&w=800&q=80",
                IsAvailable = true,
                IsVegetarian = true,
                IsSpicy = false,
                PreparationTimeMinutes = 10
            },
            new()
            {
                Name = "Belgian Molten Chocolate Lava Cake",
                Description = "Warm dark Valrhona chocolate cake with molten center, vanilla bean gelato, and raspberry coulis.",
                Category = "Desserts",
                Price = 750m,
                ImageUrl = "https://images.unsplash.com/photo-1606313564200-e75d5e30476c?auto=format&fit=crop&w=800&q=80",
                IsAvailable = true,
                IsVegetarian = true,
                IsSpicy = false,
                PreparationTimeMinutes = 15
            },
            new()
            {
                Name = "Fresh Rajshahi Mango Smoothie",
                Description = "Ripe seasonal mangoes blended with organic Greek yogurt, wildflower honey, and chilled garden mint.",
                Category = "Beverages",
                Price = 450m,
                ImageUrl = "https://images.unsplash.com/photo-1546173159-315724a31696?auto=format&fit=crop&w=800&q=80",
                IsAvailable = true,
                IsVegetarian = true,
                IsSpicy = false,
                PreparationTimeMinutes = 10
            },
            new()
            {
                Name = "Artisanal Chemex Pour-Over Coffee",
                Description = "Single-origin Ethiopian Yirgacheffe hand-poured tableside with bright citrus and floral notes.",
                Category = "Beverages",
                Price = 350m,
                ImageUrl = "https://images.unsplash.com/photo-1514432324607-a09d9b4aefdd?auto=format&fit=crop&w=800&q=80",
                IsAvailable = true,
                IsVegetarian = true,
                IsSpicy = false,
                PreparationTimeMinutes = 10
            },
            new()
            {
                Name = "Double Espresso Tonic (Out of Stock Roast)",
                Description = "Seasonal reserve espresso roast over botanical tonic — currently awaiting fresh bean restock.",
                Category = "Beverages",
                Price = 480m,
                ImageUrl = "https://images.unsplash.com/photo-1495474472287-4d71bcdd2085?auto=format&fit=crop&w=800&q=80",
                IsAvailable = false,
                IsVegetarian = true,
                IsSpicy = false,
                PreparationTimeMinutes = 8
            }
        ];

        foreach (var item in menu)
        {
            if (!existing.Any(f => string.Equals(f.Name, item.Name, StringComparison.OrdinalIgnoreCase)))
            {
                context.FoodItems.Add(item);
                existing.Add(item);
            }
        }

        await context.SaveChangesAsync();
        return existing;
    }

    public static async Task<List<Offer>> SeedOffersAsync(ApplicationDbContext context, List<Room> rooms)
    {
        var existing = await context.Offers.ToListAsync();
        if (existing.Count > 0)
        {
            return existing;
        }

        var suite502 = rooms.FirstOrDefault(r => r.RoomNumber == 502) ?? rooms.FirstOrDefault(r => r.Category == RoomCategories.Suite);
        var deluxe201 = rooms.FirstOrDefault(r => r.RoomNumber == 201) ?? rooms.FirstOrDefault(r => r.Category == RoomCategories.Deluxe);
        var now = DateTime.UtcNow;

        Offer[] offers =
        [
            new()
            {
                Title = "Moonlit Suite Escape",
                Description = "Reserve our signature Pearl Moonlit Suite (#502) with complimentary gourmet breakfast for two and 15% seasonal savings.",
                Discount = "15% OFF",
                Code = "SUITE15",
                DiscountPercentage = 15,
                RoomId = suite502?.Id,
                Category = RoomCategories.Suite,
                ImageUrl = RoomPhotos[6],
                IsActive = true,
                StartDate = now.AddDays(-15),
                ValidUntil = now.AddDays(45),
                CreatedAt = now.AddDays(-15)
            },
            new()
            {
                Title = "Weekend Deluxe Retreat",
                Description = "Unwind in any Deluxe Sanctuary with twilight spa privileges, late checkout request priority, and 12% off nightly rates.",
                Discount = "12% OFF",
                Code = "DELUXE12",
                DiscountPercentage = 12,
                RoomId = deluxe201?.Id,
                Category = RoomCategories.Deluxe,
                ImageUrl = RoomPhotos[1],
                IsActive = true,
                StartDate = now.AddDays(-20),
                ValidUntil = now.AddDays(60),
                CreatedAt = now.AddDays(-20)
            },
            new()
            {
                Title = "Velora Family Holiday Package",
                Description = "Spacious two-zone family residences with complimentary welcome patisserie tray and 18% off extended family stays.",
                Discount = "18% OFF",
                Code = "FAMILY18",
                DiscountPercentage = 18,
                RoomId = null,
                Category = RoomCategories.Family,
                ImageUrl = RoomPhotos[3],
                IsActive = true,
                StartDate = now.AddDays(-10),
                ValidUntil = now.AddDays(30),
                CreatedAt = now.AddDays(-10)
            },
            new()
            {
                Title = "Executive Corporate Week",
                Description = "Tailored for travelling executives: high-floor studio work retreats with fiber broadband and 10% corporate rate reduction.",
                Discount = "10% OFF",
                Code = "EXEC10",
                DiscountPercentage = 10,
                RoomId = null,
                Category = RoomCategories.Executive,
                ImageUrl = RoomPhotos[4],
                IsActive = true,
                StartDate = now.AddDays(-30),
                ValidUntil = now.AddDays(75),
                CreatedAt = now.AddDays(-30)
            },
            new()
            {
                Title = "Autumn Early-Bird Sanctuary (Concluded)",
                Description = "Previous seasonal campaign used for autumn early bookings across Standard rooms.",
                Discount = "20% OFF",
                Code = "AUTUMN20",
                DiscountPercentage = 20,
                RoomId = null,
                Category = RoomCategories.Standard,
                ImageUrl = RoomPhotos[0],
                IsActive = false,
                StartDate = now.AddDays(-75),
                ValidUntil = now.AddDays(-10),
                CreatedAt = now.AddDays(-75)
            }
        ];

        await context.Offers.AddRangeAsync(offers);
        await context.SaveChangesAsync();
        return offers.ToList();
    }
}
