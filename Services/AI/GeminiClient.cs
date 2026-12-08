using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Hotel_Management_System_Backend_dotNet.Services.Configuration;
using Microsoft.Extensions.Options;

namespace Hotel_Management_System_Backend_dotNet.Services.AI;

public interface IGeminiClient
{
    Task<GeminiTurnOutcome> GenerateWithToolsAsync(
        string systemPrompt,
        IReadOnlyList<JsonElement> contents,
        IReadOnlyList<object> functionDeclarations,
        CancellationToken cancellationToken = default);
}

public sealed class GeminiTurnOutcome
{
    public bool Succeeded { get; set; }
    public string? ErrorMessage { get; set; }
    public JsonElement? RawModelContent { get; set; }
    public string TextResponse { get; set; } = string.Empty;
    public bool ShouldRetryFallback { get; set; }
    public List<GeminiFunctionCallItem> FunctionCalls { get; set; } = [];
}

public sealed class GeminiFunctionCallItem
{
    public string Name { get; set; } = string.Empty;
    public JsonElement Args { get; set; }
}

public sealed class GeminiClient(
    HttpClient httpClient,
    IOptions<GeminiSettings> options,
    ILogger<GeminiClient> logger) : IGeminiClient
{
    private readonly HttpClient _httpClient = httpClient;
    private readonly GeminiSettings _settings = options.Value;
    private readonly ILogger<GeminiClient> _logger = logger;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public async Task<GeminiTurnOutcome> GenerateWithToolsAsync(
        string systemPrompt,
        IReadOnlyList<JsonElement> contents,
        IReadOnlyList<object> functionDeclarations,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_settings.ApiKey))
        {
            return new GeminiTurnOutcome
            {
                Succeeded = false,
                ErrorMessage = "Gemini API key is not configured on the server."
            };
        }

        var primaryModel = string.IsNullOrWhiteSpace(_settings.Model) ? "gemini-3.5-flash-lite" : _settings.Model.Trim();
        var result = await CallModelAsync(primaryModel, systemPrompt, contents, functionDeclarations, cancellationToken);

        if (!result.Succeeded &&
            result.ShouldRetryFallback &&
            !string.IsNullOrWhiteSpace(_settings.FallbackModel) &&
            !string.Equals(_settings.FallbackModel.Trim(), primaryModel, StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogWarning("Primary Gemini model {Model} failed ({Error}); retrying fallback {Fallback}.",
                primaryModel, result.ErrorMessage, _settings.FallbackModel);
            result = await CallModelAsync(_settings.FallbackModel.Trim(), systemPrompt, contents, functionDeclarations, cancellationToken);
        }

        return result;
    }

    private async Task<GeminiTurnOutcome> CallModelAsync(
        string model,
        string systemPrompt,
        IReadOnlyList<JsonElement> contents,
        IReadOnlyList<object> functionDeclarations,
        CancellationToken cancellationToken)
    {
        var baseUrl = _settings.BaseUrl.TrimEnd('/');
        var url = $"{baseUrl}/models/{model}:generateContent";

        var payload = new Dictionary<string, object?>
        {
            ["systemInstruction"] = new
            {
                parts = new[] { new { text = systemPrompt } }
            },
            ["contents"] = contents,
            ["generationConfig"] = new
            {
                temperature = 0.35,
                maxOutputTokens = 2048
            }
        };

        if (functionDeclarations.Count > 0)
        {
            payload["tools"] = new[]
            {
                new { functionDeclarations }
            };
            payload["toolConfig"] = new
            {
                functionCallingConfig = new { mode = "AUTO" }
            };
        }

        var jsonBody = JsonSerializer.Serialize(payload, JsonOptions);
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(jsonBody, Encoding.UTF8, "application/json")
        };
        request.Headers.Add("x-goog-api-key", _settings.ApiKey.Trim());

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(22));

        HttpResponseMessage response;
        string rawResponse;
        try
        {
            response = await _httpClient.SendAsync(request, timeoutCts.Token);
            rawResponse = await response.Content.ReadAsStringAsync(timeoutCts.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Gemini API call to {Model} timed out after 22s.", model);
            return new GeminiTurnOutcome
            {
                Succeeded = false,
                ShouldRetryFallback = true,
                ErrorMessage = $"Model '{model}' timed out. Please retry."
            };
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "Network error calling Gemini model {Model}.", model);
            return new GeminiTurnOutcome
            {
                Succeeded = false,
                ShouldRetryFallback = true,
                ErrorMessage = "Network error communicating with AI service."
            };
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                var statusInt = (int)response.StatusCode;
                _logger.LogWarning("Gemini API error ({StatusCode}) from {Model}: {Body}",
                    statusInt, model, rawResponse.Length > 500 ? rawResponse[..500] : rawResponse);

                var msg = TryExtractApiError(rawResponse) ?? $"AI service returned HTTP {statusInt}.";
                return new GeminiTurnOutcome
                {
                    Succeeded = false,
                    ShouldRetryFallback = statusInt is 404 or 429 or >= 500,
                    ErrorMessage = msg
                };
            }
        }

        using var doc = JsonDocument.Parse(rawResponse);
        if (!doc.RootElement.TryGetProperty("candidates", out var candidates) ||
            candidates.GetArrayLength() == 0)
        {
            return new GeminiTurnOutcome
            {
                Succeeded = false,
                ErrorMessage = "AI service returned an empty response."
            };
        }

        var firstCandidate = candidates[0];
        if (!firstCandidate.TryGetProperty("content", out var contentEl))
        {
            return new GeminiTurnOutcome
            {
                Succeeded = false,
                ErrorMessage = "AI response did not include content."
            };
        }

        var outcome = new GeminiTurnOutcome
        {
            Succeeded = true,
            RawModelContent = contentEl.Clone()
        };

        if (contentEl.TryGetProperty("parts", out var partsEl) && partsEl.ValueKind == JsonValueKind.Array)
        {
            var textSb = new StringBuilder();
            foreach (var part in partsEl.EnumerateArray())
            {
                if (part.TryGetProperty("text", out var textEl) && textEl.ValueKind == JsonValueKind.String)
                {
                    textSb.Append(textEl.GetString());
                }

                if (part.TryGetProperty("functionCall", out var fcEl) && fcEl.ValueKind == JsonValueKind.Object)
                {
                    var name = fcEl.TryGetProperty("name", out var nEl) ? nEl.GetString() ?? string.Empty : string.Empty;
                    var args = fcEl.TryGetProperty("args", out var aEl)
                        ? aEl.Clone()
                        : JsonDocument.Parse("{}").RootElement.Clone();

                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        outcome.FunctionCalls.Add(new GeminiFunctionCallItem
                        {
                            Name = name,
                            Args = args
                        });
                    }
                }
            }
            outcome.TextResponse = textSb.ToString().Trim();
        }

        return outcome;
    }

    private static string? TryExtractApiError(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("error", out var errEl) &&
                errEl.TryGetProperty("message", out var msgEl))
            {
                return msgEl.GetString();
            }
        }
        catch
        {
            // Ignore malformed error payloads
        }
        return null;
    }
}
