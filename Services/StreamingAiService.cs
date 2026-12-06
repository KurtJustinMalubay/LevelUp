using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace LevelUp.Services;

public sealed class OpenAiCompatibleOptions
{
    public string Provider { get; set; } = AiProviders.OpenAiCompatible;
    public string BaseUrl { get; set; } = "https://api.openai.com/v1";
    public string Model { get; set; } = "gpt-4o-mini";
    public string ApiKey { get; set; } = "";
    public bool AutoDetectModel { get; set; } = true;
}

public sealed record AiChatMessage(string Role, string Content);

public sealed class StreamingAiService
{
    private const int MaxSystemPromptCharacters = 4000;
    private const int MaxHistoryCharacters = 8000;
    private const int MaxHistoryMessages = 10;
    private const int MaxHistoryMessageCharacters = 2500;
    private static readonly TimeSpan StreamReadTimeout = TimeSpan.FromSeconds(45);

    private readonly HttpClient _http;
    private readonly AiSettingsService _settings;
    private readonly AiModelDiscoveryService _discovery;

    public StreamingAiService(
        HttpClient http,
        AiSettingsService settings,
        AiModelDiscoveryService discovery)
    {
        _http = http;
        _settings = settings;
        _discovery = discovery;
    }

    public bool IsConfigured => _settings.IsConfigured;

    public async Task StreamChatAsync(
        IReadOnlyList<AiChatMessage> messages,
        Func<string, Task> onChunk,
        CancellationToken cancellationToken,
        int maxOutputTokens = 700,
        int maxInputCharacters = MaxHistoryCharacters,
        int maxMessageCharacters = MaxHistoryMessageCharacters)
    {
        ArgumentNullException.ThrowIfNull(messages);
        ArgumentNullException.ThrowIfNull(onChunk);
        if (maxOutputTokens is < 1 or > 8000)
            throw new ArgumentOutOfRangeException(nameof(maxOutputTokens), "Output token limit must be between 1 and 8000.");
        if (maxInputCharacters is < 1 or > 40_000 || maxMessageCharacters is < 1 or > 40_000)
            throw new ArgumentOutOfRangeException(nameof(maxInputCharacters), "Input character limits must be between 1 and 40000.");
        var options = _settings.GetSnapshot();
        if (string.IsNullOrWhiteSpace(options.ApiKey)
            || string.IsNullOrWhiteSpace(options.Model)
            || !AiSettingsService.TryGetEndpoint(options.BaseUrl, out var endpoint))
            throw new InvalidOperationException("Configure the AI API key, model, and a valid base URL in Settings to use AI features.");
        if (messages.Count == 0 || messages.Any(message =>
                message.Role is not ("system" or "user" or "assistant") ||
                string.IsNullOrWhiteSpace(message.Content)))
            throw new ArgumentException("AI messages must have a supported role and non-empty content.", nameof(messages));

        messages = CompactMessages(messages, maxInputCharacters, maxMessageCharacters);
        HttpRequestException? lastRetryableError = null;
        foreach (var model in _discovery.GetFallbackModelIds())
        {
            var receivedText = false;
            try
            {
                await StreamWithModelAsync(
                    options,
                    model,
                    messages,
                    async chunk =>
                    {
                        receivedText = true;
                        await onChunk(chunk);
                    },
                    cancellationToken,
                    maxOutputTokens);
                return;
            }
            catch (HttpRequestException ex) when (IsRetryable(ex.StatusCode) && !receivedText)
            {
                lastRetryableError = ex;
            }
        }

        if (lastRetryableError is not null) throw lastRetryableError;
        throw new InvalidOperationException("No AI model is available. Scan models in the AI engine settings.");
    }

    private static IReadOnlyList<AiChatMessage> CompactMessages(
        IReadOnlyList<AiChatMessage> messages,
        int maxHistoryCharacters,
        int maxMessageCharacters)
    {
        var system = string.Join("\n\n", messages
            .Where(message => message.Role == "system")
            .Select(message => message.Content));
        if (system.Length > MaxSystemPromptCharacters)
            system = system[..MaxSystemPromptCharacters];

        var recent = messages
            .Where(message => message.Role != "system")
            .TakeLast(MaxHistoryMessages)
            .ToArray();
        var boundedHistory = new List<AiChatMessage>(recent.Length);
        var remainingCharacters = maxHistoryCharacters;
        for (var index = recent.Length - 1; index >= 0 && remainingCharacters > 0; index--)
        {
            var message = recent[index];
            var length = Math.Min(
                Math.Min(message.Content.Length, maxMessageCharacters),
                remainingCharacters);
            boundedHistory.Insert(0, new AiChatMessage(message.Role, message.Content[..length]));
            remainingCharacters -= length;
        }

        var result = new List<AiChatMessage>(boundedHistory.Count + 1);
        if (system.Length > 0) result.Add(new AiChatMessage("system", system));
        result.AddRange(boundedHistory);
        return result;
    }

    private async Task StreamWithModelAsync(
        OpenAiCompatibleOptions options,
        string model,
        IReadOnlyList<AiChatMessage> messages,
        Func<string, Task> onChunk,
        CancellationToken cancellationToken,
        int maxOutputTokens)
    {
        using var request = CreateRequest(options, model, messages, maxOutputTokens);
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var details = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!string.IsNullOrEmpty(options.ApiKey))
                details = details.Replace(options.ApiKey, "[redacted]", StringComparison.Ordinal);
            if (details.Length > 800) details = details[..800];
            throw new HttpRequestException(
                $"AI provider returned HTTP {(int)response.StatusCode} ({response.ReasonPhrase}). {details}",
                null,
                response.StatusCode);
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var reader = new StreamReader(stream);
        var eventData = new StringBuilder();
        var eventType = "";
        var receivedCharacters = 0;

        async Task<bool> FlushEventAsync()
        {
            var data = eventData.ToString();
            eventData.Clear();
            if (string.IsNullOrWhiteSpace(data)) return false;
            if (data.Trim() == "[DONE]") return true;

            var text = ReadDeltaText(options.Provider, data, eventType);
            eventType = "";
            if (text.Length == 0) return false;
            receivedCharacters += text.Length;
            await onChunk(text);
            return false;
        }

        while (true)
        {
            string? line;
            using (var readTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                readTimeout.CancelAfter(StreamReadTimeout);
                try
                {
                    line = await reader.ReadLineAsync(readTimeout.Token);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    throw new TimeoutException("The AI provider stopped sending response data for 45 seconds. Try again.");
                }
            }

            if (line is null) break;
            if (line.Length == 0)
            {
                if (await FlushEventAsync()) break;
            }
            else if (line.StartsWith("event:", StringComparison.Ordinal))
            {
                eventType = line[6..].Trim();
            }
            else if (line.StartsWith("data:", StringComparison.Ordinal))
            {
                if (eventData.Length > 0) eventData.Append('\n');
                eventData.Append(line[5..].TrimStart());
            }
        }

        if (eventData.Length > 0) await FlushEventAsync();
        if (receivedCharacters == 0)
            throw new InvalidOperationException("The AI provider completed the stream without returning any text.");
    }

    private static HttpRequestMessage CreateRequest(
        OpenAiCompatibleOptions options,
        string model,
        IReadOnlyList<AiChatMessage> messages,
        int maxOutputTokens)
    {
        var route = options.Provider switch
        {
            AiProviders.Gemini => $"models/{Uri.EscapeDataString(model)}:streamGenerateContent?alt=sse",
            AiProviders.Anthropic => "messages",
            _ => "chat/completions"
        };
        var endpoint = AiSettingsService.BuildEndpointUrl(options.BaseUrl, route);
        var request = new HttpRequestMessage(HttpMethod.Post, endpoint);

        switch (options.Provider)
        {
            case AiProviders.Gemini:
                request.Headers.TryAddWithoutValidation("x-goog-api-key", options.ApiKey.Trim());
                request.Content = JsonContent.Create(BuildGeminiBody(messages, maxOutputTokens));
                break;
            case AiProviders.Anthropic:
                request.Headers.TryAddWithoutValidation("x-api-key", options.ApiKey.Trim());
                request.Headers.TryAddWithoutValidation("anthropic-version", "2023-06-01");
                request.Content = JsonContent.Create(BuildAnthropicBody(model, messages, maxOutputTokens));
                break;
            default:
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.ApiKey.Trim());
                request.Content = JsonContent.Create(new
                {
                    model,
                    messages,
                    stream = true,
                    temperature = 0.2,
                    max_tokens = maxOutputTokens
                });
                break;
        }
        return request;
    }

    private static Dictionary<string, object> BuildGeminiBody(
        IReadOnlyList<AiChatMessage> messages,
        int maxOutputTokens)
    {
        var body = new Dictionary<string, object>
        {
            ["contents"] = messages.Where(message => message.Role != "system")
                .Select(message => new
                {
                    role = message.Role == "assistant" ? "model" : "user",
                    parts = new[] { new { text = message.Content } }
                }).ToArray(),
            ["generationConfig"] = new { temperature = 0.2, maxOutputTokens }
        };
        var system = string.Join("\n\n", messages
            .Where(message => message.Role == "system")
            .Select(message => message.Content));
        if (!string.IsNullOrWhiteSpace(system))
            body["systemInstruction"] = new { parts = new[] { new { text = system } } };
        return body;
    }

    private static Dictionary<string, object> BuildAnthropicBody(
        string model,
        IReadOnlyList<AiChatMessage> messages,
        int maxOutputTokens)
    {
        var body = new Dictionary<string, object>
        {
            ["model"] = model,
            ["max_tokens"] = maxOutputTokens,
            ["stream"] = true,
            ["temperature"] = 0.2,
            ["messages"] = messages.Where(message => message.Role != "system")
                .Select(message => new
                {
                    role = message.Role == "assistant" ? "assistant" : "user",
                    content = message.Content
                }).ToArray()
        };
        var system = string.Join("\n\n", messages
            .Where(message => message.Role == "system")
            .Select(message => message.Content));
        if (!string.IsNullOrWhiteSpace(system)) body["system"] = system;
        return body;
    }

    private static bool IsRetryable(HttpStatusCode? status) =>
        status is HttpStatusCode.BadRequest or HttpStatusCode.NotFound or HttpStatusCode.TooManyRequests;

    private static string ReadDeltaText(string provider, string data, string eventType)
    {
        using var document = JsonDocument.Parse(data);
        var root = document.RootElement;
        if (root.TryGetProperty("error", out var error))
        {
            var message = error.ValueKind == JsonValueKind.Object
                && error.TryGetProperty("message", out var errorMessage)
                ? errorMessage.GetString()
                : error.ToString();
            throw new InvalidOperationException($"AI provider error: {message}");
        }

        if (provider == AiProviders.Gemini)
            return ReadGeminiText(root);
        if (provider == AiProviders.Anthropic)
        {
            if (string.Equals(eventType, "content_block_delta", StringComparison.Ordinal)
                && root.TryGetProperty("delta", out var anthropicDelta)
                && anthropicDelta.TryGetProperty("text", out var anthropicText)
                && anthropicText.ValueKind == JsonValueKind.String)
                return anthropicText.GetString() ?? "";
            return "";
        }

        if (!root.TryGetProperty("choices", out var choices)
            || choices.ValueKind != JsonValueKind.Array
            || choices.GetArrayLength() == 0)
            return "";
        var choice = choices[0];
        if (!choice.TryGetProperty("delta", out var delta)
            || !delta.TryGetProperty("content", out var content))
            return "";
        if (content.ValueKind == JsonValueKind.String) return content.GetString() ?? "";
        if (content.ValueKind != JsonValueKind.Array) return "";

        var text = new StringBuilder();
        foreach (var part in content.EnumerateArray())
        {
            if (part.ValueKind == JsonValueKind.Object
                && part.TryGetProperty("text", out var textPart)
                && textPart.ValueKind == JsonValueKind.String)
                text.Append(textPart.GetString());
        }
        return text.ToString();
    }

    private static string ReadGeminiText(JsonElement root)
    {
        if (!root.TryGetProperty("candidates", out var candidates)
            || candidates.ValueKind != JsonValueKind.Array
            || candidates.GetArrayLength() == 0
            || !candidates[0].TryGetProperty("content", out var content)
            || !content.TryGetProperty("parts", out var parts)
            || parts.ValueKind != JsonValueKind.Array)
            return "";

        var text = new StringBuilder();
        foreach (var part in parts.EnumerateArray())
        {
            if (part.TryGetProperty("text", out var textPart) && textPart.ValueKind == JsonValueKind.String)
                text.Append(textPart.GetString());
        }
        return text.ToString();
    }
}
