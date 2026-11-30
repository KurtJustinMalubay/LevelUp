using Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage;
using Microsoft.Extensions.Logging;
using Supabase.Gotrue;

namespace LevelUp.Services;

public sealed class AuthService : IDisposable
{
    private const string SessionStorageKey = "levelup.auth.session";
    private const string DemoStorageKey = "levelup.demo.user";

    private readonly SupabaseService _supabase;
    private readonly SupabaseSessionPersistence _sessionPersistence;
    private readonly LevelUpAuthenticationStateProvider _authenticationState;
    private readonly ProtectedLocalStorage _localStorage;
    private readonly ProtectedSessionStorage _sessionStorage;
    private readonly ILogger<AuthService> _logger;
    private readonly SemaphoreSlim _storageLock = new(1, 1);
    private long _persistenceVersion;
    private bool _initialized;

    public AuthService(
        SupabaseService supabase,
        SupabaseSessionPersistence sessionPersistence,
        LevelUpAuthenticationStateProvider authenticationState,
        ProtectedLocalStorage localStorage,
        ProtectedSessionStorage sessionStorage,
        ILogger<AuthService> logger)
    {
        _supabase = supabase;
        _sessionPersistence = sessionPersistence;
        _authenticationState = authenticationState;
        _localStorage = localStorage;
        _sessionStorage = sessionStorage;
        _logger = logger;
        _sessionPersistence.Changed += OnSessionChanged;
    }

    public bool IsInitialized => _initialized;
    public bool IsConfigured => _supabase.IsConfigured;
    public bool IsAuthenticated { get; private set; }
    public bool IsDemoUser { get; private set; }
    public Guid? UserId { get; private set; }
    public string? Email { get; private set; }
    public string? InitializationError { get; private set; }
    public string AccountLabel => IsDemoUser ? "Demo athlete" : Email ?? "Athlete";

    public async Task InitializeAsync()
    {
        if (_initialized) return;

        if (IsConfigured)
        {
            try
            {
                var stored = await _localStorage.GetAsync<Session>(SessionStorageKey);
                if (stored.Success && stored.Value is not null)
                    _sessionPersistence.SetInitialSession(stored.Value);

                var session = await _supabase.InitializeAsync();
                if (session?.User is not null)
                {
                    ActivateUser(session);
                    await PersistSessionAsync(session);
                }
            }
            catch (Exception ex)
            {
                InitializationError = "Your saved sign-in could not be restored. Sign in again when Supabase is reachable.";
                _logger.LogWarning(ex, "Unable to restore the saved Supabase session.");
                _sessionPersistence.SetInitialSession(null);
            }
        }
        else
        {
            try
            {
                var storedDemoId = await _sessionStorage.GetAsync<string>(DemoStorageKey);
                if (storedDemoId.Success && Guid.TryParse(storedDemoId.Value, out var demoId))
                    ActivateDemoUser(demoId);
            }
            catch (Exception ex)
            {
                InitializationError = "The local demo session could not be restored. You can start a new demo session.";
                _logger.LogWarning(ex, "Unable to restore the local demo session.");
            }
        }

        _initialized = true;
    }

    public async Task<bool> RegisterAsync(string email, string password, string emailRedirectTo)
    {
        EnsureSupabaseConfigured();
        var session = await _supabase.SignUpAsync(email.Trim(), password, emailRedirectTo);
        if (session?.User is null || string.IsNullOrWhiteSpace(session.AccessToken))
            return false;

        ActivateUser(session);
        await PersistSessionAsync(session);
        return true;
    }

    public async Task SignInAsync(string email, string password)
    {
        EnsureSupabaseConfigured();
        var session = await _supabase.SignInAsync(email.Trim(), password);
        if (session?.User is null)
            throw new InvalidOperationException("Supabase did not return a signed-in user.");

        ActivateUser(session);
        await PersistSessionAsync(session);
    }

    public async Task ContinueAsDemoAsync()
    {
        if (IsConfigured)
            throw new InvalidOperationException("Demo access is only available when Supabase is not configured.");

        var storedDemoId = await _sessionStorage.GetAsync<string>(DemoStorageKey);
        var demoId = storedDemoId.Success && Guid.TryParse(storedDemoId.Value, out var existingId)
            ? existingId
            : Guid.NewGuid();

        await _sessionStorage.SetAsync(DemoStorageKey, demoId.ToString());
        ActivateDemoUser(demoId);
    }

    public async Task SignOutAsync()
    {
        if (IsConfigured)
            await _supabase.SignOutAsync();

        await _sessionStorage.DeleteAsync(DemoStorageKey);
        await PersistSessionAsync(null);
        ClearUser();
    }

    private void ActivateUser(Session session)
    {
        var user = session.User
            ?? throw new InvalidOperationException("Supabase returned a session without a user.");
        if (!Guid.TryParse($"{user.Id}", out var userId))
            throw new InvalidOperationException("Supabase returned a session without a valid user ID.");

        IsAuthenticated = true;
        IsDemoUser = false;
        UserId = userId;
        Email = user.Email;
        _authenticationState.SetUser(userId, Email);
    }

    private void ActivateDemoUser(Guid userId)
    {
        IsAuthenticated = true;
        IsDemoUser = true;
        UserId = userId;
        Email = null;
        _authenticationState.SetUser(userId, null, isDemo: true);
    }

    private void ClearUser()
    {
        IsAuthenticated = false;
        IsDemoUser = false;
        UserId = null;
        Email = null;
        _authenticationState.SetAnonymous();
    }

    private void OnSessionChanged(Session? session)
    {
        if (!_initialized) return;
        var version = Interlocked.Increment(ref _persistenceVersion);
        _ = PersistSessionAfterSdkChangeAsync(session, version);
    }

    private async Task PersistSessionAfterSdkChangeAsync(Session? session, long version)
    {
        await _storageLock.WaitAsync();
        try
        {
            if (version != Volatile.Read(ref _persistenceVersion)) return;
            if (session is null)
                await _localStorage.DeleteAsync(SessionStorageKey);
            else
                await _localStorage.SetAsync(SessionStorageKey, session);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unable to persist the refreshed Supabase session in protected browser storage.");
        }
        finally
        {
            _storageLock.Release();
        }
    }

    private async Task PersistSessionAsync(Session? session)
    {
        var version = Interlocked.Increment(ref _persistenceVersion);
        await _storageLock.WaitAsync();
        try
        {
            if (version != Volatile.Read(ref _persistenceVersion)) return;
            if (session is null)
                await _localStorage.DeleteAsync(SessionStorageKey);
            else
                await _localStorage.SetAsync(SessionStorageKey, session);
        }
        finally
        {
            _storageLock.Release();
        }
    }

    private void EnsureSupabaseConfigured()
    {
        if (!IsConfigured)
            throw new InvalidOperationException("Configure Supabase to register or sign in. You can continue in clearly labeled demo mode meanwhile.");
    }

    public void Dispose()
    {
        _sessionPersistence.Changed -= OnSessionChanged;
    }
}
