using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

namespace LevelUp.Models;

public static class LogTypes
{
    public const string Weight = "weight";
    public const string Exercise = "exercise";
}

/// <summary>A weigh-in (EntryType "weight") or a completed exercise for one week (EntryType "exercise").</summary>
[Table("progress_logs")]
public class ProgressLog : BaseModel
{
    [PrimaryKey("id", true)]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Column("profile_id")]
    public Guid ProfileId { get; set; }

    [Column("plan_id")]
    public Guid? PlanId { get; set; }

    [Column("entry_type")]
    public string EntryType { get; set; } = LogTypes.Weight;

    [Column("weight_kg")]
    public double? WeightKg { get; set; }

    [Column("exercise_id")]
    public Guid? ExerciseId { get; set; }

    [Column("week_number")]
    public int? WeekNumber { get; set; }

    [Column("note")]
    public string? Note { get; set; }

    [Column("logged_at")]
    public DateTime LoggedAt { get; set; } = DateTime.UtcNow;
}
