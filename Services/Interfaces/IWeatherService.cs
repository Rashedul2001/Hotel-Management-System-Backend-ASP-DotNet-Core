using Hotel_Management_System_Backend_dotNet.DTOs.Dashboard;

namespace Hotel_Management_System_Backend_dotNet.Services.Interfaces
{
    public interface IWeatherService
    {
        /// <summary>
        /// Fetches cached current and upcoming weather for the configured hotel address using Open-Meteo.
        /// Returns null gracefully if the address cannot be resolved or the upstream API is unreachable.
        /// </summary>
        Task<HotelWeatherDto?> GetWeatherForAddressAsync(
            string? hotelAddress,
            CancellationToken cancellationToken = default);
    }
}
