using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

namespace LevelUp.Models;

/// <summary>Allowed goal values (stored as text in the database).</summary>
public static class Goals
{
    public const string WeightLoss = "Weight Loss";
    public const string MuscleGain = "Muscle Gain";
    public const string Strength = "Strength Building";
    public const string Endurance = "General Endurance";

    public static readonly string[] All = [WeightLoss, MuscleGain, Strength, Endurance];

    public static string Describe(string goal) => goal switch
    {
        WeightLoss => "Burn fat with higher reps, short rests and a conditioning finisher.",
        MuscleGain => "Hypertrophy training: 8–12 reps, moderate rests, steady volume.",
        Strength => "Heavy compound lifts: 4–6 reps with long rests.",
        _ => "Higher reps and cardio work to build stamina and work capacity."
    };
}

public static class Intensities
{
    public const string Beginner = "Beginner";
    public const string Intermediate = "Intermediate";
    public const string Advanced = "Advanced";

    public static readonly string[] All = [Beginner, Intermediate, Advanced];

    public static string Describe(string intensity) => intensity switch
    {
        Beginner => "Low intensity, 3 days a week",
        Intermediate => "Moderate intensity, 4 days a week",
        _ => "High intensity, 5–6 days a week"
    };
}

public static class Sexes
{
    public const string Male = "Male";
    public const string Female = "Female";
    public const string Other = "Other";

    public static readonly string[] All = [Male, Female, Other];
}

[Table("user_goal_profiles")]
public class UserGoalProfile : BaseModel
{
    [PrimaryKey("id", true)]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Column("user_id")]
    public Guid UserId { get; set; }

    [Column("goal")]
    public string Goal { get; set; } = Goals.MuscleGain;

    [Column("current_weight_kg")]
    public double CurrentWeightKg { get; set; }

    [Column("target_weight_kg")]
    public double? TargetWeightKg { get; set; }

    [Column("height_cm")]
    public double HeightCm { get; set; } = 170;

    [Column("age")]
    public int Age { get; set; } = 25;

    [Column("sex")]
    public string Sex { get; set; } = Sexes.Other;

    [Column("intensity")]
    public string Intensity { get; set; } = Intensities.Beginner;

    [Column("duration_weeks")]
    public int DurationWeeks { get; set; } = 8;

    [Column("created_at")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
