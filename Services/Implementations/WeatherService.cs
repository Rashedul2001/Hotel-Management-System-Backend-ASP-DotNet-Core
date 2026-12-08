using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Hotel_Management_System_Backend_dotNet.DTOs.Dashboard;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using Microsoft.Extensions.Caching.Memory;

namespace Hotel_Management_System_Backend_dotNet.Services.Implementations
{
    public class WeatherService(
        HttpClient httpClient,
        IMemoryCache cache,
        ILogger<WeatherService> logger) : IWeatherService
    {
        private readonly HttpClient _httpClient = httpClient;
        private readonly IMemoryCache _cache = cache;
        private readonly ILogger<WeatherService> _logger = logger;

        private const string DefaultFallbackAddress = "Dhaka, Bangladesh";
        private static readonly TimeSpan GeocodeCacheDuration = TimeSpan.FromHours(12);
        private static readonly TimeSpan ForecastCacheDuration = TimeSpan.FromMinutes(20);

        public async Task<HotelWeatherDto?> GetWeatherForAddressAsync(
            string? hotelAddress,
            CancellationToken cancellationToken = default)
        {
            var configuredAddress = string.IsNullOrWhiteSpace(hotelAddress)
                ? DefaultFallbackAddress
                : hotelAddress.Trim();

            var cacheKey = $"velora_weather_v1:{configuredAddress.ToLowerInvariant()}";
            if (_cache.TryGetValue(cacheKey, out HotelWeatherDto? cachedWeather) && cachedWeather is not null)
            {
                return cachedWeather;
            }

            try
            {
                var location = await ResolveCoordinatesAsync(configuredAddress, cancellationToken);
                if (location is null)
                {
                    return null;
                }

                var forecastUrl =
                    $"https://api.open-meteo.com/v1/forecast?latitude={location.Latitude.ToString(CultureInfo.InvariantCulture)}" +
                    $"&longitude={location.Longitude.ToString(CultureInfo.InvariantCulture)}" +
                    "&current=temperature_2m,apparent_temperature,relative_humidity_2m,weather_code,wind_speed_10m,is_day" +
                    "&hourly=temperature_2m,weather_code,precipitation_probability" +
                    "&daily=weather_code,temperature_2m_max,temperature_2m_min,precipitation_probability_max" +
                    "&timezone=auto&forecast_days=3";

                var response = await _httpClient.GetFromJsonAsync<OpenMeteoForecastResponse>(forecastUrl, cancellationToken);
                if (response?.Current is null)
                {
                    return null;
                }

                var weather = BuildWeatherDto(configuredAddress, location, response);
                _cache.Set(cacheKey, weather, ForecastCacheDuration);
                return weather;
            }
            catch (OperationCanceledException)
            {
                return null;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Unable to fetch Open-Meteo weather for address '{Address}'", configuredAddress);
                return null;
            }
        }

        private async Task<ResolvedGeoLocation?> ResolveCoordinatesAsync(
            string address,
            CancellationToken cancellationToken)
        {
            var geoCacheKey = $"velora_geo_v1:{address.ToLowerInvariant()}";
            if (_cache.TryGetValue(geoCacheKey, out ResolvedGeoLocation? cachedGeo) && cachedGeo is not null)
            {
                return cachedGeo;
            }

            var tokens = address
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(t => !string.IsNullOrWhiteSpace(t))
                .ToList();

            if (tokens.Count == 0)
            {
                tokens.Add(DefaultFallbackAddress);
            }

            // If a trailing token is present (often country, e.g. "Bangladesh"), use it to disambiguate matching city names.
            var countryHint = tokens.Count >= 2 ? tokens[^1] : null;
            var candidateTerms = tokens.Count >= 2
                ? tokens.Take(tokens.Count - 1).Concat([tokens[^1]]).ToList()
                : tokens;

            foreach (var term in candidateTerms)
            {
                var encoded = Uri.EscapeDataString(term);
                var url = $"https://geocoding-api.open-meteo.com/v1/search?name={encoded}&count=5&language=en&format=json";
                var geoResult = await _httpClient.GetFromJsonAsync<OpenMeteoGeocodingResponse>(url, cancellationToken);

                if (geoResult?.Results is not { Count: > 0 })
                {
                    continue;
                }

                var matched = !string.IsNullOrWhiteSpace(countryHint)
                    ? geoResult.Results.FirstOrDefault(r =>
                          string.Equals(r.Country, countryHint, StringComparison.OrdinalIgnoreCase) ||
                          string.Equals(r.CountryCode, countryHint, StringComparison.OrdinalIgnoreCase))
                      ?? geoResult.Results[0]
                    : geoResult.Results[0];

                var displayName = string.IsNullOrWhiteSpace(matched.Country)
                    ? matched.Name
                    : $"{matched.Name}, {matched.Country}";

                var resolved = new ResolvedGeoLocation(displayName, matched.Latitude, matched.Longitude);
                _cache.Set(geoCacheKey, resolved, GeocodeCacheDuration);
                return resolved;
            }

            // Final fallback to Dhaka coordinates if custom text could not be geocoded at all
            var fallback = new ResolvedGeoLocation("Dhaka, Bangladesh", 23.7104, 90.40744);
            _cache.Set(geoCacheKey, fallback, TimeSpan.FromHours(1));
            return fallback;
        }

        private static HotelWeatherDto BuildWeatherDto(
            string configuredAddress,
            ResolvedGeoLocation location,
            OpenMeteoForecastResponse response)
        {
            var current = response.Current!;
            var (currentCondition, currentKind) = MapWmoCode(current.WeatherCode);
            var currentLocalTime = ParseIsoTime(current.Time) ?? DateTime.UtcNow.AddHours(6);

            var upcomingHours = ExtractUpcomingHourlyPoints(response.Hourly, currentLocalTime);
            var dailyForecast = ExtractDailyForecast(response.Daily, DateOnly.FromDateTime(currentLocalTime));
            var changeSummary = BuildUpcomingChangeSummary(
                current.Temperature2m,
                currentCondition,
                currentKind,
                response.Hourly,
                currentLocalTime,
                dailyForecast);

            return new HotelWeatherDto
            {
                LocationName = location.DisplayName,
                ConfiguredAddress = configuredAddress,
                Latitude = Math.Round(location.Latitude, 4),
                Longitude = Math.Round(location.Longitude, 4),
                CurrentTempC = Math.Round(current.Temperature2m, 1),
                FeelsLikeC = Math.Round(current.ApparentTemperature, 1),
                HumidityPercent = (int)Math.Round(current.RelativeHumidity2m),
                WindSpeedKmh = Math.Round(current.WindSpeed10m, 1),
                WeatherCode = current.WeatherCode,
                Condition = currentCondition,
                WeatherKind = currentKind,
                IsDay = current.IsDay == 1,
                ChangeSummary = changeSummary,
                UpcomingHours = upcomingHours,
                DailyForecast = dailyForecast,
                FetchedAtUtc = DateTime.UtcNow
            };
        }

        private static List<HourlyWeatherPointDto> ExtractUpcomingHourlyPoints(
            OpenMeteoHourly? hourly,
            DateTime currentLocalTime)
        {
            if (hourly?.Time is not { Count: > 0 })
            {
                return [];
            }

            var futureHours = new List<(DateTime Time, double Temp, int Code, int Precip)>();
            for (int i = 0; i < hourly.Time.Count; i++)
            {
                var dt = ParseIsoTime(hourly.Time[i]);
                if (dt is null || dt.Value <= currentLocalTime)
                {
                    continue;
                }

                var temp = i < hourly.Temperature2m.Count ? hourly.Temperature2m[i] : 0;
                var code = i < hourly.WeatherCode.Count ? hourly.WeatherCode[i] : 0;
                var precip = i < hourly.PrecipitationProbability.Count ? hourly.PrecipitationProbability[i] : 0;
                futureHours.Add((dt.Value, temp, code, precip));
            }

            // Pick 4 points spaced every 3 hours (+3h, +6h, +9h, +12h) for a clean scannable timeline
            var picked = new List<HourlyWeatherPointDto>();
            int[] offsets = [2, 5, 8, 11];
            foreach (var idx in offsets)
            {
                if (idx >= futureHours.Count)
                {
                    continue;
                }

                var item = futureHours[idx];
                var (condition, kind) = MapWmoCode(item.Code);
                picked.Add(new HourlyWeatherPointDto
                {
                    TimeLabel = item.Time.ToString("h tt", CultureInfo.InvariantCulture),
                    TempC = Math.Round(item.Temp, 0),
                    WeatherCode = item.Code,
                    Condition = condition,
                    WeatherKind = kind,
                    PrecipitationProbability = item.Precip
                });
            }

            return picked;
        }

        private static List<DailyWeatherPointDto> ExtractDailyForecast(
            OpenMeteoDaily? daily,
            DateOnly todayLocal)
        {
            if (daily?.Time is not { Count: > 0 })
            {
                return [];
            }

            var result = new List<DailyWeatherPointDto>();
            for (int i = 0; i < Math.Min(3, daily.Time.Count); i++)
            {
                if (!DateOnly.TryParse(daily.Time[i], CultureInfo.InvariantCulture, out var date))
                {
                    continue;
                }

                var code = i < daily.WeatherCode.Count ? daily.WeatherCode[i] : 0;
                var (condition, kind) = MapWmoCode(code);
                var label = date == todayLocal
                    ? "Today"
                    : date == todayLocal.AddDays(1)
                        ? "Tomorrow"
                        : date.ToString("ddd", CultureInfo.InvariantCulture);

                result.Add(new DailyWeatherPointDto
                {
                    DayLabel = label,
                    DateIso = daily.Time[i],
                    MinTempC = i < daily.Temperature2mMin.Count ? Math.Round(daily.Temperature2mMin[i], 0) : 0,
                    MaxTempC = i < daily.Temperature2mMax.Count ? Math.Round(daily.Temperature2mMax[i], 0) : 0,
                    WeatherCode = code,
                    Condition = condition,
                    WeatherKind = kind,
                    PrecipitationProbabilityMax = i < daily.PrecipitationProbabilityMax.Count ? daily.PrecipitationProbabilityMax[i] : 0
                });
            }

            return result;
        }

        private static string BuildUpcomingChangeSummary(
            double currentTemp,
            string currentCondition,
            string currentKind,
            OpenMeteoHourly? hourly,
            DateTime currentLocalTime,
            List<DailyWeatherPointDto> dailyForecast)
        {
            if (hourly?.Time is { Count: > 0 })
            {
                var windowEnd = currentLocalTime.AddHours(24);
                var currentIsWet = IsWetKind(currentKind);

                DateTime? minTime = null;
                double minTemp = currentTemp;
                DateTime? maxTime = null;
                double maxTemp = currentTemp;

                for (int i = 0; i < hourly.Time.Count; i++)
                {
                    var dt = ParseIsoTime(hourly.Time[i]);
                    if (dt is null || dt.Value <= currentLocalTime || dt.Value > windowEnd)
                    {
                        continue;
                    }

                    var temp = i < hourly.Temperature2m.Count ? hourly.Temperature2m[i] : currentTemp;
                    var code = i < hourly.WeatherCode.Count ? hourly.WeatherCode[i] : 0;
                    var precip = i < hourly.PrecipitationProbability.Count ? hourly.PrecipitationProbability[i] : 0;
                    var (cond, kind) = MapWmoCode(code);
                    var timeText = dt.Value.ToString("h:mm tt", CultureInfo.InvariantCulture);

                    if (!currentIsWet && (IsWetKind(kind) || precip >= 50))
                    {
                        return $"{cond} expected around {timeText} ({precip}% chance)";
                    }

                    if (currentIsWet && !IsWetKind(kind) && precip < 30)
                    {
                        return $"Clearing to {cond.ToLowerInvariant()} around {timeText}";
                    }

                    if (currentKind != "fog" && kind == "fog")
                    {
                        return $"Foggy conditions developing near {timeText}";
                    }

                    if (temp < minTemp)
                    {
                        minTemp = temp;
                        minTime = dt.Value;
                    }
                    if (temp > maxTemp)
                    {
                        maxTemp = temp;
                        maxTime = dt.Value;
                    }
                }

                // Highlight significant upcoming temperature swing (>= 4°C)
                var drop = currentTemp - minTemp;
                var rise = maxTemp - currentTemp;
                if (rise >= 4 && rise >= drop && maxTime.HasValue)
                {
                    return $"Warming to {Math.Round(maxTemp)}°C by {maxTime.Value.ToString("h tt", CultureInfo.InvariantCulture)}";
                }
                if (drop >= 4 && minTime.HasValue)
                {
                    return $"Cooling to {Math.Round(minTemp)}°C by {minTime.Value.ToString("h tt", CultureInfo.InvariantCulture)}";
                }
            }

            var tomorrow = dailyForecast.Count > 1 ? dailyForecast[1] : null;
            return tomorrow is not null
                ? $"Steady {currentCondition.ToLowerInvariant()} · Tomorrow: {tomorrow.Condition} ({tomorrow.MinTempC:0}°–{tomorrow.MaxTempC:0}°C)"
                : $"Steady {currentCondition.ToLowerInvariant()} over the next 24 hours";
        }

        private static bool IsWetKind(string kind) =>
            kind is "rain" or "drizzle" or "storm";

        private static DateTime? ParseIsoTime(string? value) =>
            DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
                ? parsed
                : null;

        private static (string Condition, string Kind) MapWmoCode(int code) => code switch
        {
            0 => ("Clear Sky", "clear"),
            1 => ("Mainly Clear", "clear"),
            2 => ("Partly Cloudy", "partly-cloudy"),
            3 => ("Overcast", "cloudy"),
            45 or 48 => ("Foggy", "fog"),
            51 or 53 or 55 or 56 or 57 => ("Drizzle", "drizzle"),
            61 or 63 or 65 or 66 or 67 or 80 or 81 or 82 => ("Rain", "rain"),
            71 or 73 or 75 or 77 or 85 or 86 => ("Snow", "snow"),
            95 or 96 or 99 => ("Thunderstorm", "storm"),
            _ => ("Fair", "partly-cloudy")
        };

        private sealed record ResolvedGeoLocation(string DisplayName, double Latitude, double Longitude);

        private sealed class OpenMeteoGeocodingResponse
        {
            [JsonPropertyName("results")]
            public List<OpenMeteoGeoItem>? Results { get; set; }
        }

        private sealed class OpenMeteoGeoItem
        {
            [JsonPropertyName("name")]
            public string Name { get; set; } = string.Empty;

            [JsonPropertyName("country")]
            public string? Country { get; set; }

            [JsonPropertyName("country_code")]
            public string? CountryCode { get; set; }

            [JsonPropertyName("latitude")]
            public double Latitude { get; set; }

            [JsonPropertyName("longitude")]
            public double Longitude { get; set; }
        }

        private sealed class OpenMeteoForecastResponse
        {
            [JsonPropertyName("current")]
            public OpenMeteoCurrent? Current { get; set; }

            [JsonPropertyName("hourly")]
            public OpenMeteoHourly? Hourly { get; set; }

            [JsonPropertyName("daily")]
            public OpenMeteoDaily? Daily { get; set; }
        }

        private sealed class OpenMeteoCurrent
        {
            [JsonPropertyName("time")]
            public string? Time { get; set; }

            [JsonPropertyName("temperature_2m")]
            public double Temperature2m { get; set; }

            [JsonPropertyName("apparent_temperature")]
            public double ApparentTemperature { get; set; }

            [JsonPropertyName("relative_humidity_2m")]
            public double RelativeHumidity2m { get; set; }

            [JsonPropertyName("weather_code")]
            public int WeatherCode { get; set; }

            [JsonPropertyName("wind_speed_10m")]
            public double WindSpeed10m { get; set; }

            [JsonPropertyName("is_day")]
            public int IsDay { get; set; }
        }

        private sealed class OpenMeteoHourly
        {
            [JsonPropertyName("time")]
            public List<string> Time { get; set; } = [];

            [JsonPropertyName("temperature_2m")]
            public List<double> Temperature2m { get; set; } = [];

            [JsonPropertyName("weather_code")]
            public List<int> WeatherCode { get; set; } = [];

            [JsonPropertyName("precipitation_probability")]
            public List<int> PrecipitationProbability { get; set; } = [];
        }

        private sealed class OpenMeteoDaily
        {
            [JsonPropertyName("time")]
            public List<string> Time { get; set; } = [];

            [JsonPropertyName("weather_code")]
            public List<int> WeatherCode { get; set; } = [];

            [JsonPropertyName("temperature_2m_max")]
            public List<double> Temperature2mMax { get; set; } = [];

            [JsonPropertyName("temperature_2m_min")]
            public List<double> Temperature2mMin { get; set; } = [];

            [JsonPropertyName("precipitation_probability_max")]
            public List<int> PrecipitationProbabilityMax { get; set; } = [];
        }
    }
}
