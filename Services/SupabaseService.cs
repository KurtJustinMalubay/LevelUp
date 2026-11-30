using LevelUp.Models;
using Supabase.Gotrue;
using static Supabase.Postgrest.Constants;

namespace LevelUp.Services;

/// <summary>
/// The only class that talks to Supabase. Razor components never reference the SDK.
/// The client is optional; the local demo store is used when configuration is missing.
/// </summary>
public class SupabaseService
{
    private readonly Supabase.Client? _client;
    private readonly LocalDemoStore _demoStore;
    private readonly SupabaseSessionPersistence _sessionPersistence;
    private readonly SemaphoreSlim _initLock = new(1, 1);
    private bool _initialized;

    public SupabaseService(
        IServiceProvider services,
        LocalDemoStore demoStore,
        SupabaseSessionPersistence sessionPersistence)
    {
        _client = services.GetService<Supabase.Client>();
        _demoStore = demoStore;
        _sessionPersistence = sessionPersistence;
        _client?.Auth.SetPersistence(_sessionPersistence);
    }

    public bool IsConfigured => _client is not null;
    public bool IsDemoMode => _client is null;

    /// <summary>True when the URL and key are real values rather than the placeholders in appsettings.json.</summary>
    public static bool IsValidConfig(string? url, string? key) =>
        !string.IsNullOrWhiteSpace(url) && !string.IsNullOrWhiteSpace(key)
        && !url.Contains("YOUR_", StringComparison.OrdinalIgnoreCase)
        && !key.Contains("YOUR_", StringComparison.OrdinalIgnoreCase)
        && Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);

    private async Task<Supabase.Client> ClientAsync()
    {
        if (_client is null) throw new InvalidOperationException("Supabase is not configured.");
        if (!_initialized)
        {
            await _initLock.WaitAsync();
            try
            {
                if (!_initialized)
                {
                    await _client.InitializeAsync();
                    _initialized = true;
                }
            }
            finally { _initLock.Release(); }
        }
        return _client;
    }

    public async Task<Session?> InitializeAsync()
    {
        if (IsDemoMode) return null;
        var client = await ClientAsync();
        return client.Auth.CurrentSession;
    }

    public async Task<Session?> SignUpAsync(string email, string password, string emailRedirectTo)
    {
        var client = await ClientAsync();
        var result = await client.Auth.SignUpAsync(
            Supabase.Gotrue.Constants.SignUpType.Email,
            email,
            password,
            new Supabase.Gotrue.SignUpOptions { RedirectTo = emailRedirectTo },
            CancellationToken.None);
        return result.Session;
    }

    public async Task<Session?> SignInAsync(string email, string password)
    {
        var client = await ClientAsync();
        return await client.Auth.SignInWithPassword(email, password);
    }

    public async Task SignOutAsync()
    {
        var client = await ClientAsync();
        await client.Auth.SignOut();
    }

    public async Task<UserAiSettings?> GetAiSettingsAsync(Guid userId)
    {
        if (userId == Guid.Empty)
            throw new InvalidOperationException("AI settings require a signed-in account.");
        var client = await ClientAsync();
        var result = await client.From<UserAiSettings>()
            .Filter("user_id", Operator.Equals, userId.ToString())
            .Limit(1)
            .Get();
        return result.Models.FirstOrDefault();
    }

    public async Task SaveAiSettingsAsync(UserAiSettings settings)
    {
        if (settings.UserId == Guid.Empty)
            throw new InvalidOperationException("AI settings require a signed-in account.");
        var client = await ClientAsync();
        await client.From<UserAiSettings>().Upsert(settings);
    }

    // ---------- Profile ----------
    public async Task<UserGoalProfile?> GetLatestProfileAsync(Guid userId)
    {
        if (IsDemoMode) return _demoStore.GetLatestProfile(userId);
        var c = await ClientAsync();
        var r = await c.From<UserGoalProfile>()
            .Filter("user_id", Operator.Equals, userId.ToString())
            .Order("created_at", Ordering.Descending)
            .Limit(1)
            .Get();
        return r.Models.FirstOrDefault();
    }

    public async Task<UserGoalProfile> UpsertProfileAsync(UserGoalProfile profile)
    {
        if (profile.UserId == Guid.Empty)
            throw new InvalidOperationException("The profile must be assigned to a signed-in user before it can be saved.");
        if (IsDemoMode) return _demoStore.UpsertProfile(profile);
        var c = await ClientAsync();
        var r = await c.From<UserGoalProfile>().Upsert(profile);
        return r.Models.FirstOrDefault() ?? profile;
    }

    // ---------- Plan & exercises ----------
    public async Task<WorkoutPlan?> GetLatestPlanAsync(Guid profileId)
    {
        if (IsDemoMode) return _demoStore.GetLatestPlan(profileId);
        var c = await ClientAsync();
        var r = await c.From<WorkoutPlan>()
            .Filter("profile_id", Operator.Equals, profileId.ToString())
            .Order("created_at", Ordering.Descending)
            .Limit(1)
            .Get();
        return r.Models.FirstOrDefault();
    }

    public async Task<List<WorkoutExercise>> GetExercisesAsync(Guid planId)
    {
        if (IsDemoMode) return _demoStore.GetExercises(planId);
        var c = await ClientAsync();
        var r = await c.From<WorkoutExercise>()
            .Filter("plan_id", Operator.Equals, planId.ToString())
            .Get();
        return r.Models.OrderBy(e => e.DayNumber).ThenBy(e => e.OrderIndex).ToList();
    }

    /// <summary>Saves the new plan first, then removes older plans so a failure never leaves the user with nothing.</summary>
    public async Task ReplacePlanAsync(WorkoutPlan plan, List<WorkoutExercise> exercises)
    {
        if (IsDemoMode)
        {
            _demoStore.ReplacePlan(plan, exercises);
            return;
        }
        var c = await ClientAsync();
        await c.From<WorkoutPlan>().Insert(plan);
        await c.From<WorkoutExercise>().Insert(exercises);
        await c.From<WorkoutPlan>()
            .Filter("profile_id", Operator.Equals, plan.ProfileId.ToString())
            .Filter("id", Operator.NotEqual, plan.Id.ToString())
            .Delete();
    }

    // ---------- Progress logs ----------
    public async Task<List<ProgressLog>> GetLogsAsync(Guid profileId)
    {
        if (IsDemoMode) return _demoStore.GetLogs(profileId);
        var c = await ClientAsync();
        var r = await c.From<ProgressLog>()
            .Filter("profile_id", Operator.Equals, profileId.ToString())
            .Order("logged_at", Ordering.Ascending)
            .Limit(1000)
            .Get();
        return r.Models.ToList();
    }

    public async Task<List<HydrationLog>> GetHydrationLogsAsync(Guid profileId)
    {
        if (IsDemoMode) return _demoStore.GetHydrationLogs(profileId);
        var c = await ClientAsync();
        var r = await c.From<HydrationLog>()
            .Filter("profile_id", Operator.Equals, profileId.ToString())
            .Order("logged_at", Ordering.Descending)
            .Limit(1000)
            .Get();
        return r.Models.ToList();
    }

    public async Task AddHydrationLogAsync(HydrationLog log)
    {
        if (IsDemoMode)
        {
            _demoStore.AddHydrationLog(log);
            return;
        }
        var c = await ClientAsync();
        await c.From<HydrationLog>().Insert(log);
    }

    public async Task AddLogsAsync(List<ProgressLog> logs)
    {
        if (logs.Count == 0) return;
        if (IsDemoMode)
        {
            _demoStore.AddLogs(logs);
            return;
        }
        var c = await ClientAsync();
        await c.From<ProgressLog>().Insert(logs);
    }

    public async Task DeleteLogAsync(Guid id)
    {
        if (IsDemoMode)
        {
            _demoStore.DeleteLog(id);
            return;
        }
        var c = await ClientAsync();
        await c.From<ProgressLog>().Filter("id", Operator.Equals, id.ToString()).Delete();
    }
}
