using LevelUp.Models;

namespace LevelUp.Services;

/// <summary>In-memory data store used when Supabase credentials are not configured.</summary>
public sealed class LocalDemoStore
{
    private readonly object _sync = new();
    private readonly List<UserGoalProfile> _profiles = [];
    private readonly List<WorkoutPlan> _plans = [];
    private readonly List<WorkoutExercise> _exercises = [];
    private readonly List<ProgressLog> _logs = [];
    private readonly List<HydrationLog> _hydrationLogs = [];

    public UserGoalProfile? GetLatestProfile(Guid userId)
    {
        lock (_sync) return _profiles.Where(p => p.UserId == userId).OrderByDescending(p => p.CreatedAt).FirstOrDefault();
    }

    public UserGoalProfile UpsertProfile(UserGoalProfile profile)
    {
        lock (_sync)
        {
            _profiles.RemoveAll(p => p.Id == profile.Id);
            _profiles.Add(profile);
            return profile;
        }
    }

    public WorkoutPlan? GetLatestPlan(Guid profileId)
    {
        lock (_sync) return _plans.Where(p => p.ProfileId == profileId).OrderByDescending(p => p.CreatedAt).FirstOrDefault();
    }

    public List<WorkoutExercise> GetExercises(Guid planId)
    {
        lock (_sync) return _exercises.Where(e => e.PlanId == planId).OrderBy(e => e.DayNumber).ThenBy(e => e.OrderIndex).ToList();
    }

    public void ReplacePlan(WorkoutPlan plan, List<WorkoutExercise> exercises)
    {
        lock (_sync)
        {
            var oldPlanIds = _plans.Where(p => p.ProfileId == plan.ProfileId && p.Id != plan.Id).Select(p => p.Id).ToHashSet();
            _plans.RemoveAll(p => oldPlanIds.Contains(p.Id));
            _exercises.RemoveAll(e => oldPlanIds.Contains(e.PlanId));
            _logs.RemoveAll(log =>
                log.EntryType == LogTypes.Exercise
                && log.PlanId is Guid planId
                && oldPlanIds.Contains(planId));
            _plans.RemoveAll(p => p.Id == plan.Id);
            _plans.Add(plan);
            _exercises.AddRange(exercises);
        }
    }

    public List<ProgressLog> GetLogs(Guid profileId)
    {
        lock (_sync) return _logs.Where(log => log.ProfileId == profileId).OrderBy(log => log.LoggedAt).Take(1000).ToList();
    }

    public List<HydrationLog> GetHydrationLogs(Guid profileId)
    {
        lock (_sync)
            return _hydrationLogs.Where(log => log.ProfileId == profileId)
                .OrderByDescending(log => log.LoggedAt).Take(1000).ToList();
    }

    public void AddHydrationLog(HydrationLog log)
    {
        lock (_sync) _hydrationLogs.Add(log);
    }

    public void AddLogs(List<ProgressLog> logs)
    {
        lock (_sync) _logs.AddRange(logs);
    }

    public void DeleteLog(Guid id)
    {
        lock (_sync) _logs.RemoveAll(log => log.Id == id);
    }
}
