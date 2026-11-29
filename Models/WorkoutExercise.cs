using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

namespace LevelUp.Models;

/// <summary>
/// One exercise in the weekly template. The same template repeats every week;
/// completion for a given week is stored as a <see cref="ProgressLog"/>.
/// </summary>
[Table("workout_exercises")]
public class WorkoutExercise : BaseModel
{
    [PrimaryKey("id", true)]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Column("plan_id")]
    public Guid PlanId { get; set; }

    [Column("day_number")]
    public int DayNumber { get; set; }

    [Column("day_label")]
    public string DayLabel { get; set; } = "";

    [Column("order_index")]
    public int OrderIndex { get; set; }

    [Column("name")]
    public string Name { get; set; } = "";

    [Column("muscle_group")]
    public string MuscleGroup { get; set; } = "";

    [Column("sets")]
    public int Sets { get; set; }

    /// <summary>Text so it can hold ranges ("8-12") and timed work ("30-45 sec").</summary>
    [Column("reps")]
    public string Reps { get; set; } = "";

    [Column("rest_seconds")]
    public int RestSeconds { get; set; }

    [Column("instructions")]
    public string Instructions { get; set; } = "";

    [Column("is_conditioning")]
    public bool IsConditioning { get; set; }
}
