using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

namespace LevelUp.Models;

[Table("workout_plans")]
public class WorkoutPlan : BaseModel
{
    [PrimaryKey("id", true)]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Column("profile_id")]
    public Guid ProfileId { get; set; }

    [Column("name")]
    public string Name { get; set; } = "";

    [Column("split_name")]
    public string SplitName { get; set; } = "";

    [Column("days_per_week")]
    public int DaysPerWeek { get; set; }

    [Column("duration_weeks")]
    public int DurationWeeks { get; set; }

    [Column("started_at")]
    public DateTime StartedAt { get; set; } = DateTime.UtcNow;

    [Column("created_at")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
