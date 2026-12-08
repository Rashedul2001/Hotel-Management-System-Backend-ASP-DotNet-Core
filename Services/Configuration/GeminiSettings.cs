namespace Hotel_Management_System_Backend_dotNet.Services.Configuration;

public sealed class GeminiSettings
{
    public string ApiKey { get; set; } = string.Empty;
    public string Model { get; set; } = "gemini-3.5-flash-lite";
    public string FallbackModel { get; set; } = "gemini-3.1-flash-lite";
    public string BaseUrl { get; set; } = "https://generativelanguage.googleapis.com/v1beta";
    public int MaxToolLoops { get; set; } = 6;
    public int HistoryTurnLimit { get; set; } = 16;
    public int PendingActionTtlMinutes { get; set; } = 15;
}
