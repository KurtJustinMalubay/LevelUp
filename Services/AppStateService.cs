using LevelUp.Models;

namespace LevelUp.Services;

public enum LoadStatus { Idle, Loading, Error, Ready, Demo }

/// <summary>Scoped (per circuit) container that keeps the active profile, plan and logs in sync across pages.</summary>
public class AppStateService
{
    private readonly SupabaseService _db;
    private readonly AuthService _auth;
    private List<WorkoutExercise> _exercises = [];
    private List<ProgressLog> _logs = [];
    private List<HydrationLog> _hydrationLogs = [];

    public AppStateService(SupabaseService db, AuthService auth)
    {
        _db = db;
        _auth = auth;
    }

    public event Action? Changed;

    public LoadStatus Status { get; private set; } = LoadStatus.Idle;
    public string? Error { get; private set; }
    public string? ActionError { get; private set; }
    public string? HydrationError { get; private set; }
    public UserGoalProfile? Profile { get; private set; }
    public WorkoutPlan? Plan { get; private set; }
    public IReadOnlyList<WorkoutExercise> Exercises => _exercises;
    public IReadOnlyList<ProgressLog> Logs => _logs;
    public IReadOnlyList<HydrationLog> HydrationLogs => _hydrationLogs;

    private void Notify() => Changed?.Invoke();

    // ---------- Loading ----------
    public async Task EnsureLoadedAsync()
    {
        if (Status == LoadStatus.Idle) await ReloadAsync();
    }

    public async Task ReloadAsync()
    {
        Status = LoadStatus.Loading;
        Error = null;
        HydrationError = null;
        Notify();
        try
        {
            if (_auth.UserId is not Guid userId)
            {
                Profile = null;
                Plan = null;
                _exercises = [];
                _logs = [];
                _hydrationLogs = [];
                Status = LoadStatus.Idle;
                return;
            }

            Profile = await _db.GetLatestProfileAsync(userId);
            Plan = null;
            _exercises = [];
            _logs = [];
            _hydrationLogs = [];
            if (Profile is not null)
            {
                Plan = await _db.GetLatestPlanAsync(Profile.Id);
                if (Plan is not null) _exercises = await _db.GetExercisesAsync(Plan.Id);
                _logs = await _db.GetLogsAsync(Profile.Id);
                try
                {
                    _hydrationLogs = await _db.GetHydrationLogsAsync(Profile.Id);
                }
                catch (Exception ex) when (IsMissingHydrationTable(ex))
                {
                    HydrationError = "Water tracking needs the hydration_logs table. Run the updated schema.sql in Supabase to enable it.";
                }
            }
            Status = _db.IsDemoMode ? LoadStatus.Demo : LoadStatus.Ready;
        }
        catch (Exception ex)
        {
            Status = LoadStatus.Error;
            Error = Friendly(ex);
        }
        finally
        {
            Notify();
        }
    }

    private static string Friendly(Exception ex)
    {
        var msg = ex.Message;
        if (msg.Contains("relation", StringComparison.OrdinalIgnoreCase) || msg.Contains("PGRST205") || msg.Contains("does not exist", StringComparison.OrdinalIgnoreCase))
            return "The database tables were not found. Run schema.sql in the Supabase SQL Editor, then try again.";
        if (msg.Contains("JWT", StringComparison.OrdinalIgnoreCase) || msg.Contains("apikey", StringComparison.OrdinalIgnoreCase) || msg.Contains("401"))
            return "Supabase rejected the API key. Check Supabase:Key in appsettings.json.";
        if (ex is HttpRequestException or TaskCanceledException)
            return "Couldn't reach Supabase. Check your internet connection and the Supabase:Url value.";
        return $"Something went wrong talking to Supabase: {msg}";
    }

    private static bool IsMissingHydrationTable(Exception ex)
    {
        var message = ex.ToString();
        return message.Contains("hydration_logs", StringComparison.OrdinalIgnoreCase)
            && (message.Contains("PGRST205", StringComparison.OrdinalIgnoreCase)
                || message.Contains("relation", StringComparison.OrdinalIgnoreCase)
                || message.Contains("does not exist", StringComparison.OrdinalIgnoreCase));
    }

    // ---------- Plan lifecycle ----------
    public async Task<string?> SavePlanAsync(UserGoalProfile profile, WorkoutPlan plan, List<WorkoutExercise> exercises)
    {
        try
        {
            var lastWeight = WeightLogs.LastOrDefault()?.WeightKg;
            var firstTime = Profile is null;
            if (_auth.UserId is not Guid userId) return "Sign in before saving a plan.";
            profile.UserId = userId;
            await _db.UpsertProfileAsync(profile);

            if (lastWeight is null || Math.Abs(lastWeight.Value - profile.CurrentWeightKg) > 0.05)
            {
                await _db.AddLogsAsync([new ProgressLog
                {
                    ProfileId = profile.Id,
                    EntryType = LogTypes.Weight,
                    WeightKg = profile.CurrentWeightKg,
                    Note = firstTime ? "Starting weight" : "Updated when a new plan was created"
                }]);
            }

            await _db.ReplacePlanAsync(plan, exercises);
            await ReloadAsync();
            return Status is LoadStatus.Ready or LoadStatus.Demo ? null : Error;
        }
        catch (Exception ex)
        {
            return Friendly(ex);
        }
    }

    // ---------- Plan helpers ----------
    public int CurrentWeek
    {
        get
        {
            if (Plan is null) return 0;
            var days = (DateTime.UtcNow - Plan.StartedAt.ToUniversalTime()).TotalDays;
            return Math.Clamp((int)Math.Floor(days / 7) + 1, 1, Plan.DurationWeeks);
        }
    }

    public bool PlanEnded => Plan is not null && (DateTime.UtcNow - Plan.StartedAt.ToUniversalTime()).TotalDays >= Plan.DurationWeeks * 7;

    public IReadOnlyList<int> DayNumbers => _exercises.Select(e => e.DayNumber).Distinct().OrderBy(d => d).ToList();

    public List<WorkoutExercise> ExercisesForDay(int day) =>
        _exercises.Where(e => e.DayNumber == day).OrderBy(e => e.OrderIndex).ToList();

    public string DayLabel(int day) => _exercises.FirstOrDefault(e => e.DayNumber == day)?.DayLabel ?? $"Day {day}";

    // ---------- Completion ----------
    public IEnumerable<ProgressLog> WeightLogs => _logs.Where(l => l.EntryType == LogTypes.Weight).OrderBy(l => l.LoggedAt);
    public IEnumerable<ProgressLog> ExerciseLogs => _logs.Where(l => l.EntryType == LogTypes.Exercise);

    private ProgressLog? FindLog(Guid exerciseId, int week) =>
        _logs.FirstOrDefault(l => l.EntryType == LogTypes.Exercise && l.ExerciseId == exerciseId && l.WeekNumber == week);

    public bool IsDone(WorkoutExercise e, int week) => FindLog(e.Id, week) is not null;

    public int DoneCount(int day, int week) => ExercisesForDay(day).Count(e => IsDone(e, week));

    public bool IsDayDone(int day, int week)
    {
        var list = ExercisesForDay(day);
        return list.Count > 0 && list.All(e => IsDone(e, week));
    }

    public async Task ToggleExerciseAsync(WorkoutExercise e, int week)
    {
        ActionError = null;
        try
        {
            var existing = FindLog(e.Id, week);
            if (existing is not null)
            {
                await _db.DeleteLogAsync(existing.Id);
                _logs.Remove(existing);
            }
            else
            {
                var log = NewExerciseLog(e, week);
                await _db.AddLogsAsync([log]);
                _logs.Add(log);
            }
        }
        catch (Exception ex) { ActionError = Friendly(ex); }
        Notify();
    }

    /// <summary>Marks every exercise of the day done, or clears them all if the day was already complete.</summary>
    public async Task ToggleDayAsync(int day, int week)
    {
        ActionError = null;
        try
        {
            var list = ExercisesForDay(day);
            var missing = list.Where(e => !IsDone(e, week)).ToList();
            if (missing.Count > 0)
            {
                var logs = missing.Select(e => NewExerciseLog(e, week)).ToList();
                await _db.AddLogsAsync(logs);
                _logs.AddRange(logs);
            }
            else
            {
                foreach (var e in list)
                {
                    var existing = FindLog(e.Id, week);
                    if (existing is null) continue;
                    await _db.DeleteLogAsync(existing.Id);
                    _logs.Remove(existing);
                }
            }
        }
        catch (Exception ex) { ActionError = Friendly(ex); }
        Notify();
    }

    private ProgressLog NewExerciseLog(WorkoutExercise e, int week) => new()
    {
        ProfileId = Profile!.Id,
        PlanId = Plan!.Id,
        EntryType = LogTypes.Exercise,
        ExerciseId = e.Id,
        WeekNumber = week
    };

    // ---------- Weight ----------
    public async Task<string?> AddWeightAsync(DateTime localDate, double kg, string? note)
    {
        if (Profile is null) return "Create a plan first.";
        try
        {
            var noon = new DateTime(localDate.Year, localDate.Month, localDate.Day, 12, 0, 0, DateTimeKind.Local).ToUniversalTime();
            var log = new ProgressLog
            {
                ProfileId = Profile.Id,
                PlanId = Plan?.Id,
                EntryType = LogTypes.Weight,
                WeightKg = kg,
                Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
                LoggedAt = noon
            };
            await _db.AddLogsAsync([log]);
            _logs.Add(log);
            Notify();
            return null;
        }
        catch (Exception ex) { return Friendly(ex); }
    }

    public async Task<string?> DeleteLogAsync(ProgressLog log)
    {
        try
        {
            await _db.DeleteLogAsync(log.Id);
            _logs.Remove(log);
            Notify();
            return null;
        }
        catch (Exception ex) { return Friendly(ex); }
    }

    public int HydrationForDate(DateTime localDate) => _hydrationLogs
        .Where(log => log.LoggedAt.ToLocalTime().Date == localDate.Date)
        .Sum(log => log.AmountMl);

    public async Task<string?> AddHydrationAsync(int amountMl)
    {
        if (Profile is null) return "Create a plan first.";
        if (amountMl is not (250 or 500)) return "Choose a 250 ml or 500 ml serving.";
        try
        {
            var log = new HydrationLog
            {
                ProfileId = Profile.Id,
                AmountMl = amountMl,
                LoggedAt = DateTime.UtcNow
            };
            await _db.AddHydrationLogAsync(log);
            _hydrationLogs.Add(log);
            Notify();
            return null;
        }
        catch (Exception ex) { return Friendly(ex); }
    }

    // ---------- Stats ----------
    public double? StartWeight => WeightLogs.FirstOrDefault()?.WeightKg ?? Profile?.CurrentWeightKg;
    public double? CurrentWeight => WeightLogs.LastOrDefault()?.WeightKg ?? Profile?.CurrentWeightKg;

    public double? GoalProgressPercent
    {
        get
        {
            if (Profile?.TargetWeightKg is not double target || StartWeight is not double start || CurrentWeight is not double now) return null;
            var total = start - target;
            if (Math.Abs(total) < 0.05) return 100;
            return Math.Clamp((start - now) / total * 100, 0, 100);
        }
    }

    public int WeeklyExerciseCount => _exercises.Count;

    public int ExercisesDoneInWeek(int week) => ExerciseLogs.Count(l => l.WeekNumber == week);

    public int SessionsDoneInWeek(int week) => DayNumbers.Count(d => IsDayDone(d, week));

    public int AdherencePercent
    {
        get
        {
            if (Plan is null || _exercises.Count == 0) return 0;
            var expected = _exercises.Count * CurrentWeek;
            var done = ExerciseLogs.Count(l => (l.WeekNumber ?? 0) <= CurrentWeek);
            return Math.Min(100, (int)Math.Round(100.0 * done / expected));
        }
    }

    /// <summary>Consecutive training days; up to two rest days between sessions keep the streak alive.</summary>
    public int Streak
    {
        get
        {
            var days = ExerciseLogs.Select(l => l.LoggedAt.ToLocalTime().Date).Distinct().OrderByDescending(d => d).ToList();
            if (days.Count == 0 || (DateTime.Now.Date - days[0]).TotalDays > 3) return 0;
            var streak = 1;
            for (var i = 1; i < days.Count && (days[i - 1] - days[i]).TotalDays <= 3; i++) streak++;
            return streak;
        }
    }
}
