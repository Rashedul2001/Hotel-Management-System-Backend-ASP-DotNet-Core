using System.Text.Json;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using Microsoft.Extensions.Options;

namespace Hotel_Management_System_Backend_dotNet.Services.Implementations
{
    public class SSLCommerzService(
        HttpClient httpClient,
        IOptions<SSLCommerzSettings> options,
        IConfiguration configuration,
        IHotelSettingsService hotelSettingsService,
        ILogger<SSLCommerzService> logger) : ISSLCommerzService
    {
        private readonly HttpClient _httpClient = httpClient;
        private readonly SSLCommerzSettings _settings = options.Value;
        private readonly IConfiguration _configuration = configuration;
        private readonly IHotelSettingsService _hotelSettingsService = hotelSettingsService;
        private readonly ILogger<SSLCommerzService> _logger = logger;

        public async Task<SSLCommerzInitResponse> InitiatePaymentAsync(
            Booking booking,
            string customerAddress,
            string customerCity,
            CancellationToken cancellationToken = default)
        {
            var backendBaseUrl = _configuration["Backend:BaseUrl"] ?? "http://localhost:5052";

            var endpoint = $"{_settings.BaseUrl.TrimEnd('/')}/gwprocess/v4/api.php";
            var hotelSettings = await _hotelSettingsService.GetHotelSettingsAsync(cancellationToken);

            var address = string.IsNullOrWhiteSpace(customerAddress) ? "Dhaka" : customerAddress;
            var city = string.IsNullOrWhiteSpace(customerCity) ? "Dhaka" : customerCity;
            var phone = string.IsNullOrWhiteSpace(booking.GuestPhone) ? hotelSettings.FallbackGuestPhone : booking.GuestPhone;
            var email = string.IsNullOrWhiteSpace(booking.GuestEmail) ? hotelSettings.FallbackGuestEmail : booking.GuestEmail;
            var name = string.IsNullOrWhiteSpace(booking.GuestName) ? "Hotel Guest" : booking.GuestName;

            var postData = new Dictionary<string, string>
            {
                ["store_id"] = _settings.StoreId,
                ["store_passwd"] = _settings.StorePassword,
                ["total_amount"] = booking.TotalPrice.ToString("F0"), 
                ["currency"] = "BDT",
                ["tran_id"] = booking.Id.ToString(),
                ["success_url"] = $"{backendBaseUrl}/api/payments/sslcommerz/success",
                ["fail_url"] = $"{backendBaseUrl}/api/payments/sslcommerz/fail",
                ["cancel_url"] = $"{backendBaseUrl}/api/payments/sslcommerz/cancel",
                ["ipn_url"] = $"{backendBaseUrl}/api/payments/sslcommerz/ipn",

                // Customer info
                ["cus_name"] = name,
                ["cus_email"] = email,
                ["cus_add1"] = address,
                ["cus_city"] = city,
                ["cus_state"] = "Dhaka",
                ["cus_postcode"] = "1212",
                ["cus_country"] = "Bangladesh",
                ["cus_phone"] = phone,

                // Shipment info
                ["shipping_method"] = "NO",
                ["num_of_item"] = "1",

                // Product info
                ["product_name"] = booking.Room?.Name ?? "Hotel Room Booking",
                ["product_category"] = "Hotel",
                ["product_profile"] = "general",

                // Card and EMI options
                ["emi_option"] = "0",

                // Custom parameters
                ["value_a"] = booking.Id.ToString(),
                ["value_b"] = booking.UserId
            };

            using var content = new FormUrlEncodedContent(postData);

            try
            {
                var response = await _httpClient.PostAsync(endpoint, content, cancellationToken);
                var json = await response.Content.ReadAsStringAsync(cancellationToken);

                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                var status = root.TryGetProperty("status", out var statusProp) ? statusProp.GetString() ?? "" : "";
                var failedReason = root.TryGetProperty("failedreason", out var failProp) ? failProp.GetString() : null;
                var sessionKey = root.TryGetProperty("sessionkey", out var sessionProp) ? sessionProp.GetString() : null;
                var gatewayUrl = root.TryGetProperty("GatewayPageURL", out var gwProp) ? gwProp.GetString() : null;

                if (!string.Equals(status, "SUCCESS", StringComparison.OrdinalIgnoreCase))
                {
                    _logger.LogWarning("SSLCommerz initialization failed. Status: {Status}, Reason: {Reason}", status, failedReason);
                }

                return new SSLCommerzInitResponse
                {
                    Status = status,
                    FailedReason = failedReason,
                    SessionKey = sessionKey,
                    GatewayPageURL = gatewayUrl
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Exception when initiating SSLCommerz payment for booking {BookingId}", booking.Id);
                return new SSLCommerzInitResponse
                {
                    Status = "FAILED",
                    FailedReason = ex.Message
                };
            }
        }

        public async Task<SSLCommerzInitResponse> InitiateCustomPaymentAsync(
            string tranId,
            decimal amount,
            string productName,
            string customerName,
            string customerEmail,
            string customerPhone,
            string customerAddress = "Dhaka",
            string customerCity = "Dhaka",
            string? customValA = null,
            string? customValB = null,
            CancellationToken cancellationToken = default)
        {
            var backendBaseUrl = _configuration["Backend:BaseUrl"] ?? "http://localhost:5052";
            var endpoint = $"{_settings.BaseUrl.TrimEnd('/')}/gwprocess/v4/api.php";
            var hotelSettings = await _hotelSettingsService.GetHotelSettingsAsync(cancellationToken);

            var address = string.IsNullOrWhiteSpace(customerAddress) ? "Dhaka" : customerAddress;
            var city = string.IsNullOrWhiteSpace(customerCity) ? "Dhaka" : customerCity;
            var phone = string.IsNullOrWhiteSpace(customerPhone) ? hotelSettings.FallbackGuestPhone : customerPhone;
            var email = string.IsNullOrWhiteSpace(customerEmail) ? hotelSettings.FallbackGuestEmail : customerEmail;
            var name = string.IsNullOrWhiteSpace(customerName) ? "Hotel Guest" : customerName;

            var postData = new Dictionary<string, string>
            {
                ["store_id"] = _settings.StoreId,
                ["store_passwd"] = _settings.StorePassword,
                ["total_amount"] = amount.ToString("F0"),
                ["currency"] = "BDT",
                ["tran_id"] = tranId,
                ["success_url"] = $"{backendBaseUrl}/api/payments/sslcommerz/success",
                ["fail_url"] = $"{backendBaseUrl}/api/payments/sslcommerz/fail",
                ["cancel_url"] = $"{backendBaseUrl}/api/payments/sslcommerz/cancel",
                ["ipn_url"] = $"{backendBaseUrl}/api/payments/sslcommerz/ipn",

                // Customer info
                ["cus_name"] = name,
                ["cus_email"] = email,
                ["cus_add1"] = address,
                ["cus_city"] = city,
                ["cus_state"] = "Dhaka",
                ["cus_postcode"] = "1212",
                ["cus_country"] = "Bangladesh",
                ["cus_phone"] = phone,

                // Shipment info
                ["shipping_method"] = "NO",
                ["num_of_item"] = "1",

                // Product info
                ["product_name"] = string.IsNullOrWhiteSpace(productName) ? "Hotel Velora Services" : productName,
                ["product_category"] = "Hotel",
                ["product_profile"] = "general",

                ["emi_option"] = "0",

                ["value_a"] = customValA ?? tranId,
                ["value_b"] = customValB ?? "CustomService"
            };

            using var content = new FormUrlEncodedContent(postData);

            try
            {
                var response = await _httpClient.PostAsync(endpoint, content, cancellationToken);
                var json = await response.Content.ReadAsStringAsync(cancellationToken);

                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                var status = root.TryGetProperty("status", out var statusProp) ? statusProp.GetString() ?? "" : "";
                var failedReason = root.TryGetProperty("failedreason", out var failProp) ? failProp.GetString() : null;
                var sessionKey = root.TryGetProperty("sessionkey", out var sessionProp) ? sessionProp.GetString() : null;
                var gatewayUrl = root.TryGetProperty("GatewayPageURL", out var gwProp) ? gwProp.GetString() : null;

                if (!string.Equals(status, "SUCCESS", StringComparison.OrdinalIgnoreCase))
                {
                    _logger.LogWarning("SSLCommerz custom payment init failed. Status: {Status}, Reason: {Reason}", status, failedReason);
                }

                return new SSLCommerzInitResponse
                {
                    Status = status,
                    FailedReason = failedReason,
                    SessionKey = sessionKey,
                    GatewayPageURL = gatewayUrl
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Exception when initiating SSLCommerz custom payment for {TranId}", tranId);
                return new SSLCommerzInitResponse
                {
                    Status = "FAILED",
                    FailedReason = ex.Message
                };
            }
        }

        public async Task<SSLCommerzValidationResponse> ValidatePaymentAsync(
            string valId,
            CancellationToken cancellationToken = default)
        {
            var endpoint = $"{_settings.BaseUrl.TrimEnd('/')}/validator/api/validationserverAPI.php?" +
                           $"val_id={Uri.EscapeDataString(valId)}" +
                           $"&store_id={Uri.EscapeDataString(_settings.StoreId)}" +
                           $"&store_passwd={Uri.EscapeDataString(_settings.StorePassword)}" +
                           $"&format=json";

            try
            {
                var response = await _httpClient.GetAsync(endpoint, cancellationToken);
                var json = await response.Content.ReadAsStringAsync(cancellationToken);

                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                var status = root.TryGetProperty("status", out var s) ? s.GetString() ?? "" : "";
                var tranId = root.TryGetProperty("tran_id", out var t) ? t.GetString() : null;
                var val = root.TryGetProperty("val_id", out var v) ? v.GetString() : valId;
                var amount = root.TryGetProperty("amount", out var a) ? a.GetString() : null;
                var cardType = root.TryGetProperty("card_type", out var ct) ? ct.GetString() : null;
                var bankTranId = root.TryGetProperty("bank_tran_id", out var bt) ? bt.GetString() : null;
                var cardBrand = root.TryGetProperty("card_brand", out var cb) ? cb.GetString() : null;
                var currency = root.TryGetProperty("currency", out var curr) ? curr.GetString() : null;

                return new SSLCommerzValidationResponse
                {
                    Status = status,
                    TranId = tranId,
                    ValId = val,
                    Amount = amount,
                    CardType = cardType,
                    BankTranId = bankTranId,
                    CardBrand = cardBrand,
                    Currency = currency
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Exception when validating SSLCommerz payment for val_id {ValId}", valId);
                return new SSLCommerzValidationResponse
                {
                    Status = "FAILED"
                };
            }
        }
    }
}
