using Hotel_Management_System_Backend_dotNet.Entities;

namespace Hotel_Management_System_Backend_dotNet.Services.Interfaces
{
    public class SSLCommerzSettings
    {
        public string StoreId { get; set; } = "testbox";
        public string StorePassword { get; set; } = "qwerty";
        public bool IsSandbox { get; set; } = true;
        public string BaseUrl { get; set; } = "https://sandbox.sslcommerz.com";
    }

    public class SSLCommerzInitResponse
    {
        public string Status { get; set; } = string.Empty;
        public string? FailedReason { get; set; }
        public string? SessionKey { get; set; }
        public string? GatewayPageURL { get; set; }
    }

    public class SSLCommerzValidationResponse
    {
        public string Status { get; set; } = string.Empty;
        public string? TranId { get; set; }
        public string? ValId { get; set; }
        public string? Amount { get; set; }
        public string? CardType { get; set; }
        public string? BankTranId { get; set; }
        public string? CardBrand { get; set; }
        public string? Currency { get; set; }
    }

    public interface ISSLCommerzService
    {
        Task<SSLCommerzInitResponse> InitiatePaymentAsync(
            Booking booking,
            string customerAddress,
            string customerCity,
            CancellationToken cancellationToken = default);

        Task<SSLCommerzInitResponse> InitiateCustomPaymentAsync(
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
            CancellationToken cancellationToken = default);

        Task<SSLCommerzValidationResponse> ValidatePaymentAsync(
            string valId,
            CancellationToken cancellationToken = default);
    }
}
