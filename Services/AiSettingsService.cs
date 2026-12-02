using LevelUp.Models;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LevelUp.Services;

public static class AiProviders
{
    public const string OpenAiCompatible = "OpenAI-compatible";
    public const string Gemini = "Google Gemini";
    public const string Anthropic = "Anthropic";

    public static readonly string[] All = [OpenAiCompatible, Gemini, Anthropic];
}

public sealed class AiSettingsService
{
    private readonly object _sync = new();
    private readonly OpenAiCompatibleOptions _options;
    private readonly OpenAiCompatibleOptions _defaults;
    private readonly AuthService _auth;
    private readonly SupabaseService _supabase;
    private readonly IDataProtectionProvider _dataProtection;
    private readonly ILogger<AiSettingsService> _logger;
    private readonly SemaphoreSlim _persistenceLock = new(1, 1);
    private bool _storageLoaded;

    public AiSettingsService(
        IOptions<OpenAiCompatibleOptions> configuredOptions,
        AuthService auth,
        SupabaseService supabase,
        IDataProtectionProvider dataProtection,
        ILogger<AiSettingsService> logger)
    {
        var configured = configuredOptions.Value;
        _auth = auth;
        _supabase = supabase;
        _dataProtection = dataProtection;
        _logger = logger;
        _defaults = Copy(configured);
        _options = new OpenAiCompatibleOptions
        {
            Provider = configured.Provider,
            BaseUrl = configured.BaseUrl,
            Model = configured.Model,
            ApiKey = configured.ApiKey,
            AutoDetectModel = configured.AutoDetectModel
        };
    }

    public string BaseUrl
    {
        get { lock (_sync) return _options.BaseUrl; }
    }

    public string Model
    {
        get { lock (_sync) return _options.Model; }
    }

    public string Provider
    {
        get { lock (_sync) return _options.Provider; }
    }

    public bool AutoDetectModel
    {
        get { lock (_sync) return _options.AutoDetectModel; }
    }

    public bool HasApiKey
    {
        get { lock (_sync) return !string.IsNullOrWhiteSpace(_options.ApiKey); }
    }

    public bool IsConfigured
    {
        get
        {
            var options = GetSnapshot();
            return !string.IsNullOrWhiteSpace(options.ApiKey)
                && !string.IsNullOrWhiteSpace(options.Model)
                && TryGetEndpoint(options.BaseUrl, out _);
        }
    }

    public event Action? Changed;
    public event Action? ConfigurationChanged;
    public string? PersistenceError { get; private set; }

    public void ResetForAccountChange()
    {
        lock (_sync)
        {
            _options.Provider = _defaults.Provider;
            _options.BaseUrl = _defaults.BaseUrl;
            _options.Model = _defaults.Model;
            _options.ApiKey = _defaults.ApiKey;
            _options.AutoDetectModel = _defaults.AutoDetectModel;
            _storageLoaded = false;
            PersistenceError = null;
        }
        ConfigurationChanged?.Invoke();
        Changed?.Invoke();
    }

    public async Task LoadAsync()
    {
        await _persistenceLock.WaitAsync();
        try
        {
            if (_storageLoaded) return;

            try
            {
                if (_auth.IsAuthenticated && !_auth.IsDemoUser
                    && _auth.UserId is Guid userId && _supabase.IsConfigured)
                {
                    var settings = await _supabase.GetAiSettingsAsync(userId);
                    if (settings is not null)
                    {
                        var apiKey = string.IsNullOrEmpty(settings.ApiKeyCiphertext)
                            ? ""
                            : CreateProtector(userId).Unprotect(settings.ApiKeyCiphertext);
                        if (!TryUpdate(
                                settings.Provider,
                                settings.ApiBaseUrl,
                                settings.Model,
                                apiKey,
                                settings.AutoDetectModel,
                                clearApiKey: true,
                                out var error))
                            throw new InvalidOperationException($"Saved AI settings are invalid: {error}");
                    }
                }
            }
            catch (Exception ex)
            {
                PersistenceError = "Encrypted AI settings could not be loaded. Check the database schema and server Data Protection keys.";
                _logger.LogError(ex, "Unable to load encrypted AI settings for the signed-in account.");
            }
            _storageLoaded = true;
        }
        finally
        {
            _persistenceLock.Release();
        }
    }

    public async Task<bool> PersistAsync()
    {
        await _persistenceLock.WaitAsync();
        try
        {
            if (!_auth.IsAuthenticated || _auth.IsDemoUser || _auth.UserId is not Guid userId || !_supabase.IsConfigured)
            {
                PersistenceError = "AI settings are active for this demo session only. Sign in with a connected database to save them to your account.";
                return false;
            }

            var settings = GetSnapshot();
            var ciphertext = string.IsNullOrEmpty(settings.ApiKey)
                ? ""
                : CreateProtector(userId).Protect(settings.ApiKey);
            await _supabase.SaveAiSettingsAsync(new UserAiSettings
            {
                UserId = userId,
                Provider = settings.Provider,
                ApiBaseUrl = settings.BaseUrl,
                Model = settings.Model,
                ApiKeyCiphertext = ciphertext,
                AutoDetectModel = settings.AutoDetectModel,
                UpdatedAt = DateTime.UtcNow
            });
            PersistenceError = null;
            _storageLoaded = true;
            return true;
        }
        catch (Exception ex)
        {
            PersistenceError = "AI settings could not be saved to your account. Check the database schema and try again.";
            _logger.LogError(ex, "Unable to save encrypted AI settings for the signed-in account.");
            return false;
        }
        finally
        {
            _persistenceLock.Release();
        }
    }

    private IDataProtector CreateProtector(Guid userId) =>
        _dataProtection.CreateProtector("LevelUp.AiSettings.ApiKey.v1", userId.ToString("N"));

    private static OpenAiCompatibleOptions Copy(OpenAiCompatibleOptions options) => new()
    {
        Provider = options.Provider,
        BaseUrl = options.BaseUrl,
        Model = options.Model,
        ApiKey = options.ApiKey,
        AutoDetectModel = options.AutoDetectModel
    };

    public bool TryUpdate(
        string? provider,
        string? baseUrl,
        string? model,
        string? apiKey,
        bool autoDetectModel,
        bool clearApiKey,
        out string? error)
    {
        error = null;
        var normalizedProvider = provider?.Trim();
        if (normalizedProvider is null || !AiProviders.All.Contains(normalizedProvider, StringComparer.Ordinal))
        {
            error = "Choose a supported AI provider.";
            return false;
        }

        var normalizedBaseUrl = baseUrl?.Trim().TrimEnd('/');
        if (string.IsNullOrWhiteSpace(normalizedBaseUrl))
        {
            error = "Enter a provider base URL.";
            return false;
        }
        if (!TryGetEndpoint(normalizedBaseUrl, out _))
        {
            error = "Use an HTTPS provider URL. HTTP is allowed only for a loopback development endpoint.";
            return false;
        }

        var normalizedModel = model?.Trim() ?? "";
        if (!autoDetectModel && string.IsNullOrWhiteSpace(normalizedModel))
        {
            error = "Enter or select the provider's model name.";
            return false;
        }

        lock (_sync)
        {
            var providerChanged = _options.Provider != normalizedProvider;
            _options.Provider = normalizedProvider;
            _options.BaseUrl = normalizedBaseUrl;
            _options.AutoDetectModel = autoDetectModel;
            if (providerChanged && string.IsNullOrWhiteSpace(apiKey))
                _options.ApiKey = "";
            else if (!string.IsNullOrWhiteSpace(apiKey))
                _options.ApiKey = apiKey.Trim();
            else if (clearApiKey)
                _options.ApiKey = "";
            if (!string.IsNullOrWhiteSpace(normalizedModel))
                _options.Model = normalizedModel;
            else if (providerChanged)
                _options.Model = "";
        }

        ConfigurationChanged?.Invoke();
        Changed?.Invoke();
        return true;
    }

    public void SelectModel(string model)
    {
        if (string.IsNullOrWhiteSpace(model)) return;
        lock (_sync)
        {
            _options.Model = model.Trim();
            _options.AutoDetectModel = false;
        }
        Changed?.Invoke();
    }

    public void UseAutoModel(string model)
    {
        if (string.IsNullOrWhiteSpace(model)) return;
        lock (_sync)
        {
            _options.Model = model.Trim();
            _options.AutoDetectModel = true;
        }
        Changed?.Invoke();
    }

    internal OpenAiCompatibleOptions GetSnapshot()
    {
        lock (_sync)
        {
            return new OpenAiCompatibleOptions
            {
                Provider = _options.Provider,
                BaseUrl = _options.BaseUrl,
                Model = _options.Model,
                ApiKey = _options.ApiKey,
                AutoDetectModel = _options.AutoDetectModel
            };
        }
    }

    public static bool TryGetEndpoint(string? baseUrl, out Uri endpoint)
    {
        endpoint = null!;
        if (string.IsNullOrWhiteSpace(baseUrl)) return false;

        var endpointUrl = BuildEndpointUrl(baseUrl, "chat/completions");
        if (!Uri.TryCreate(endpointUrl, UriKind.Absolute, out var uri)) return false;
        if (uri.UserInfo.Length > 0 || uri.Query.Length > 0 || uri.Fragment.Length > 0)
            return false;
        if (uri.Scheme != Uri.UriSchemeHttps
            && !(uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback))
            return false;

        endpoint = uri;
        return true;
    }

    public static string BuildEndpointUrl(string baseUrl, string path)
    {
        var root = baseUrl.Trim().TrimEnd('/');
        foreach (var suffix in new[] { "/chat/completions", "/messages", "/models" })
        {
            if (root.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                root = root[..^suffix.Length];
                break;
            }
        }
        return $"{root}/{path}";
    }

    public static string DefaultBaseUrl(string provider) => provider switch
    {
        AiProviders.Gemini => "https://generativelanguage.googleapis.com/v1beta",
        AiProviders.Anthropic => "https://api.anthropic.com/v1",
        _ => "https://api.openai.com/v1"
    };
}
