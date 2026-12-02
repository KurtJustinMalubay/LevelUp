using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace LevelUp.Services;

public sealed record AiDiscoveredModel(string Id, string DisplayName);

public sealed class AiModelDiscoveryService
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly AiSettingsService _settings;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private IReadOnlyList<AiDiscoveredModel> _models = [];
    private string? _cacheProvider;
    private string? _cacheBaseUrl;
    private DateTimeOffset? _lastScan;

    public AiModelDiscoveryService(IHttpClientFactory httpClientFactory, AiSettingsService settings)
    {
        _httpClientFactory = httpClientFactory;
        _settings = settings;
        _settings.ConfigurationChanged += ClearCache;
    }

    public IReadOnlyList<AiDiscoveredModel> Models => _models;
    public bool IsRefreshing { get; private set; }
    public bool IsConnected { get; private set; }
    public string? Error { get; private set; }
    public HttpStatusCode? ErrorStatus { get; private set; }
    public DateTimeOffset? LastScan => _lastScan;
    public event Action? Changed;

    public string StatusLabel => IsConnected
        ? $"AI Ready · {(_settings.AutoDetectModel ? "Auto: " : "")}{_settings.Model}"
        : "AI Offline";

    public IReadOnlyList<string> GetFallbackModelIds()
    {
        var current = _settings.Model;
        var discovered = IsCacheCurrent()
            ? _models.Select(model => model.Id)
            : [];
        return new[] { current }
            .Concat(discovered)
            .Where(model => !string.IsNullOrWhiteSpace(model))
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    public async Task<bool> RefreshAsync(bool force = false, CancellationToken cancellationToken = default)
    {
        var options = _settings.GetSnapshot();
        if (string.IsNullOrWhiteSpace(options.ApiKey))
        {
            ClearCache();
            Error = "Add an API key in Settings to discover models.";
            Notify();
            return false;
        }

        if (!force && IsCacheCurrent() && _lastScan is DateTimeOffset lastScan
            && DateTimeOffset.UtcNow - lastScan < CacheDuration)
            return IsConnected;

        await _refreshLock.WaitAsync(cancellationToken);
        try
        {
            if (!force && IsCacheCurrent() && _lastScan is DateTimeOffset cachedAt
                && DateTimeOffset.UtcNow - cachedAt < CacheDuration)
                return IsConnected;

            IsRefreshing = true;
            Error = null;
            ErrorStatus = null;
            Notify();

            using var request = CreateListModelsRequest(options);
            using var response = await _httpClientFactory.CreateClient("AiProvider")
                .SendAsync(request, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                ErrorStatus = response.StatusCode;
                Error = BuildProviderError(response.StatusCode, body, options.ApiKey);
                IsConnected = false;
                _models = [];
                return false;
            }

            var models = ParseModels(options.Provider, body);
            if (models.Count == 0)
            {
                Error = "The provider returned no supported text-generation models.";
                IsConnected = false;
                _models = [];
                return false;
            }

            _models = RankModels(models);
            _cacheProvider = options.Provider;
            _cacheBaseUrl = options.BaseUrl;
            _lastScan = DateTimeOffset.UtcNow;
            IsConnected = true;
            if (options.AutoDetectModel)
                _settings.UseAutoModel(_models[0].Id);
            return true;
        }
        catch (HttpRequestException ex)
        {
            ErrorStatus = ex.StatusCode;
            Error = SafeError(ex.Message, options.ApiKey);
            IsConnected = false;
            _models = [];
            return false;
        }
        catch (JsonException ex)
        {
            Error = $"Could not read the provider's model list: {SafeError(ex.Message, options.ApiKey)}";
            IsConnected = false;
            _models = [];
            return false;
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            Error = $"The provider's model-list request timed out: {SafeError(ex.Message, options.ApiKey)}";
            IsConnected = false;
            _models = [];
            return false;
        }
        finally
        {
            IsRefreshing = false;
            _lastScan = DateTimeOffset.UtcNow;
            _refreshLock.Release();
            Notify();
        }
    }

    private HttpRequestMessage CreateListModelsRequest(OpenAiCompatibleOptions options)
    {
        var url = AiSettingsService.BuildEndpointUrl(options.BaseUrl, "models");
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        switch (options.Provider)
        {
            case AiProviders.Gemini:
                request.Headers.TryAddWithoutValidation("x-goog-api-key", options.ApiKey);
                request.RequestUri = new Uri($"{url}?pageSize=100");
                break;
            case AiProviders.Anthropic:
                request.Headers.TryAddWithoutValidation("x-api-key", options.ApiKey);
                request.Headers.TryAddWithoutValidation("anthropic-version", "2023-06-01");
                request.RequestUri = new Uri($"{url}?limit=100");
                break;
            default:
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.ApiKey);
                break;
        }
        return request;
    }

    private static List<AiDiscoveredModel> ParseModels(string provider, string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var arrayName = provider switch
        {
            AiProviders.Gemini => "models",
            _ => "data"
        };
        if (!root.TryGetProperty(arrayName, out var models) || models.ValueKind != JsonValueKind.Array)
            return [];

        var result = new List<AiDiscoveredModel>();
        foreach (var model in models.EnumerateArray())
        {
            var id = ReadString(model, provider == AiProviders.Gemini ? "name" : "id");
            if (string.IsNullOrWhiteSpace(id)) continue;
            if (provider == AiProviders.Gemini && !SupportsGeminiTextGeneration(model)) continue;

            id = id.StartsWith("models/", StringComparison.Ordinal) ? id["models/".Length..] : id;
            if (!IsPotentialTextModel(id)) continue;

            var displayName = ReadString(model, provider == AiProviders.Anthropic ? "display_name" : "displayName");
            result.Add(new AiDiscoveredModel(id, string.IsNullOrWhiteSpace(displayName) ? id : displayName));
        }
        return result.DistinctBy(model => model.Id, StringComparer.Ordinal).ToList();
    }

    private static bool SupportsGeminiTextGeneration(JsonElement model)
    {
        return model.TryGetProperty("supportedGenerationMethods", out var methods)
            && methods.ValueKind == JsonValueKind.Array
            && methods.EnumerateArray().Any(method =>
                method.ValueKind == JsonValueKind.String
                && string.Equals(method.GetString(), "generateContent", StringComparison.OrdinalIgnoreCase));
    }

    private static string? ReadString(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static bool IsPotentialTextModel(string id)
    {
        var value = id.ToLowerInvariant();
        string[] excluded =
        [
            "embed", "whisper", "text-to-speech", "tts", "audio", "transcription",
            "moderation", "dall-e", "imagegen", "image-generation", "realtime"
        ];
        return !excluded.Any(value.Contains);
    }

    private static List<AiDiscoveredModel> RankModels(IEnumerable<AiDiscoveredModel> models) =>
        models.OrderByDescending(model => Rank(model.Id))
            .ThenBy(model => model.Id, StringComparer.Ordinal)
            .ToList();

    private static int Rank(string modelId)
    {
        var value = modelId.ToLowerInvariant();
        var score = 0;
        string[] fastTerms = ["flash", "mini", "small", "fast", "instant", "haiku"];
        string[] heavyTerms = ["opus", "ultra", "preview", "experimental", "deprecated", "legacy"];
        if (fastTerms.Any(value.Contains)) score += 20;
        if (heavyTerms.Any(value.Contains)) score -= 15;
        return score;
    }

    private static string BuildProviderError(HttpStatusCode status, string body, string apiKey)
    {
        var details = SafeError(body, apiKey);
        if (details.Length > 500) details = details[..500];
        return status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
            ? $"The provider rejected the API key. {details}"
            : $"The provider returned HTTP {(int)status}. {details}";
    }

    private static string SafeError(string message, string apiKey) =>
        string.IsNullOrEmpty(apiKey) ? message : message.Replace(apiKey, "[redacted]", StringComparison.Ordinal);

    private bool IsCacheCurrent() =>
        string.Equals(_cacheProvider, _settings.Provider, StringComparison.Ordinal)
        && string.Equals(_cacheBaseUrl, _settings.BaseUrl, StringComparison.Ordinal);

    private void ClearCache()
    {
        _models = [];
        _cacheProvider = null;
        _cacheBaseUrl = null;
        _lastScan = null;
        IsConnected = false;
        Error = null;
        ErrorStatus = null;
        Notify();
    }

    private void Notify() => Changed?.Invoke();
}
