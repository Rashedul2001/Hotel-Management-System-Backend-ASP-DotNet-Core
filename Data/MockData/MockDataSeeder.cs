using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Entities.Authorization;
using Microsoft.AspNetCore.Identity;

namespace Hotel_Management_System_Backend_dotNet.Data.MockData;

/// <summary>
/// Unified development database seeder orchestrating hotel configuration, rooms,
/// canonical staff &amp; guest accounts, and interconnected past/present/future operations.
/// </summary>
public static class MockDataSeeder
{
    public static async Task SeedAllAsync(
        ApplicationDbContext context,
        UserManager<ApplicationUser>? userManager = null,
        RoleManager<IdentityRole>? _ = null)
    {
        var amenities = await MockHotelCatalogSeeder.SeedAmenitiesAsync(context);
        var roomTypes = await MockHotelCatalogSeeder.SeedRoomTypesAsync(context);
        await MockHotelCatalogSeeder.SeedHotelSettingsAsync(context);

        var rooms = await MockHotelCatalogSeeder.SeedRoomsCatalogAsync(context, roomTypes, amenities);
        await MockHotelCatalogSeeder.SeedGalleryImagesAsync(context);
        var foodItems = await MockHotelCatalogSeeder.SeedFoodItemsAsync(context);
        var offers = await MockHotelCatalogSeeder.SeedOffersAsync(context, rooms);

        if (userManager is not null)
        {
            var people = await MockUsersAndStaffSeeder.SeedPeopleAsync(context, userManager, rooms);
            await MockOperationsSeeder.SeedOperationalGraphAsync(context, people, rooms, foodItems, offers);
        }
    }

    public static async Task SeedRoomsAsync(ApplicationDbContext context)
    {
        await SeedAllAsync(context);
    }
}
