using LevelUp.Models;

namespace LevelUp.Services;

/// <summary>
/// Deterministic gym programme generator: the same profile and variant always produce the same plan.
/// Days are lists of movement patterns; each pattern is a pool of exercises and the variant rotates the pick.
/// </summary>
public class WorkoutGeneratorService
{
    private sealed record Item(string Name, string How, string? Reps = null);
    private sealed record Pattern(string Muscle, bool Compound, Item[] Items);
    private sealed record DayDef(string Label, string[] Slots);

    // Pools are ordered from most beginner-friendly to most technical (barbell last).
    private static readonly Dictionary<string, Pattern> Patterns = new()
    {
        ["Squat"] = new("Quads & Glutes", true, [
            new("Goblet Squat", "Hold a dumbbell at your chest, keep elbows inside your knees and squat as deep as you can with an upright torso."),
            new("Leg Press", "Feet shoulder-width on the platform. Lower until knees reach about 90 degrees, then press without locking out."),
            new("Barbell Back Squat", "Bar on your upper back, brace your core, sit down between your hips to parallel or below, then drive up through mid-foot.")]),
        ["Hinge"] = new("Hamstrings & Glutes", true, [
            new("Hip Thrust", "Upper back on a bench, bar or dumbbell over your hips. Drive hips up, squeeze glutes at the top, lower under control."),
            new("Cable Pull-Through", "Face away from the cable, push hips back with a flat spine, then squeeze glutes to stand tall."),
            new("Romanian Deadlift", "Soft knees, push hips back while the bar slides down your thighs until you feel a hamstring stretch, then stand up.")]),
        ["HPush"] = new("Chest", true, [
            new("Machine Chest Press", "Set the seat so handles sit at mid-chest. Press forward without shrugging, return slowly."),
            new("Dumbbell Bench Press", "Shoulder blades pinched, lower dumbbells to chest level with elbows about 45 degrees from your body, press up."),
            new("Barbell Bench Press", "Eyes under the bar, feet planted, lower to mid-chest with control and press back up in a slight arc.")]),
        ["IncPush"] = new("Upper Chest", true, [
            new("Incline Machine Press", "Press handles up and slightly forward, keeping shoulders down and back."),
            new("Incline Dumbbell Press", "Bench at 30 degrees. Lower to upper chest, press up and bring the dumbbells together without clanging."),
            new("Incline Barbell Press", "Bench at 30 degrees, lower the bar to your upper chest and press straight up.")]),
        ["VPush"] = new("Shoulders", true, [
            new("Machine Shoulder Press", "Adjust the seat so handles start at ear height. Press overhead, keeping ribs down."),
            new("Seated Dumbbell Shoulder Press", "Back supported, press dumbbells overhead until arms are straight, lower to ear level."),
            new("Standing Overhead Press", "Squeeze glutes, press the bar overhead and move your head through once it passes your forehead.")]),
        ["HPull"] = new("Back", true, [
            new("Chest-Supported Row", "Chest on the pad, pull elbows back and squeeze shoulder blades together, lower slowly."),
            new("Seated Cable Row", "Sit tall, pull the handle to your stomach, pause, and let your shoulder blades stretch forward on the way back."),
            new("One-Arm Dumbbell Row", "Hand and knee on a bench, flat back. Row the dumbbell to your hip without twisting.")]),
        ["VPull"] = new("Lats", true, [
            new("Lat Pulldown", "Grip slightly wider than shoulders, lean back a touch and pull the bar to your upper chest."),
            new("Neutral-Grip Pulldown", "Palms facing each other, drive elbows down to your ribs, control the bar on the way up."),
            new("Assisted Pull-Up", "Start from a dead hang, pull your chest toward the bar, lower for a count of three.")]),
        ["Lunge"] = new("Quads & Glutes", true, [
            new("Dumbbell Step-Up", "Place your whole foot on a box and stand up using the front leg, lower slowly."),
            new("Walking Lunge", "Take long steps, lower until the back knee almost touches the floor, push through the front heel."),
            new("Bulgarian Split Squat", "Rear foot on a bench, lower straight down until the front thigh is parallel, then stand.")]),
        ["LegCurl"] = new("Hamstrings", false, [
            new("Lying Leg Curl", "Curl the pad toward your glutes without lifting your hips, lower for three seconds."),
            new("Seated Leg Curl", "Adjust the pad above your heels, curl down and back, return slowly.")]),
        ["Lateral"] = new("Side Delts", false, [
            new("Dumbbell Lateral Raise", "Slight bend in the elbows, raise out to the sides to shoulder height, lower slowly."),
            new("Cable Lateral Raise", "Stand side-on to the cable and raise your arm out to shoulder height without swinging.")]),
        ["RearDelt"] = new("Rear Delts", false, [
            new("Face Pull", "Pull the rope to your forehead with elbows high, squeeze and pause."),
            new("Reverse Pec Deck", "Chest on the pad, sweep arms back until in line with your shoulders.")]),
        ["Biceps"] = new("Biceps", false, [
            new("Dumbbell Curl", "Elbows pinned at your sides, curl up and squeeze, lower fully."),
            new("Cable Curl", "Stand tall, curl the handle to shoulder height and keep tension on the way down."),
            new("Hammer Curl", "Palms facing each other, curl without swinging your torso.")]),
        ["Triceps"] = new("Triceps", false, [
            new("Cable Triceps Pushdown", "Elbows at your sides, push down until arms are straight, return until forearms are just past parallel."),
            new("Overhead Triceps Extension", "Hold one dumbbell overhead with both hands, lower behind your head, extend up."),
            new("EZ-Bar Skull Crusher", "Lie on a bench, lower the bar toward your forehead by bending only the elbows, extend.")]),
        ["Fly"] = new("Chest", false, [
            new("Pec Deck Fly", "Elbows slightly bent, bring handles together in front of your chest and hold for a beat."),
            new("Cable Fly", "Step forward with a slight lean, sweep hands together in a wide arc.")]),
        ["Calves"] = new("Calves", false, [
            new("Standing Calf Raise", "Rise onto the balls of your feet, pause at the top, lower to a full stretch."),
            new("Seated Calf Raise", "Knees under the pad, press up through your toes, pause, lower fully.")]),
        ["Core"] = new("Core", false, [
            new("Plank", "Forearms down, body in one straight line, squeeze glutes and abs and breathe steadily.", "30-45 sec"),
            new("Cable Crunch", "Kneel facing the cable, curl your ribs toward your hips, exhale at the bottom."),
            new("Dead Bug", "Lie on your back, lower opposite arm and leg while keeping your lower back pressed to the floor.", "10 per side")]),
    };

    public static DayOfWeek[] Schedule(int daysPerWeek) => daysPerWeek switch
    {
        <= 3 => [DayOfWeek.Monday, DayOfWeek.Wednesday, DayOfWeek.Friday],
        4 => [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Thursday, DayOfWeek.Friday],
        5 => [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday],
        _ => [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday]
    };

    private static readonly DayDef UpperA = new("Upper Body A", ["HPush", "HPull", "VPush", "VPull", "Biceps", "Triceps"]);
    private static readonly DayDef UpperB = new("Upper Body B", ["IncPush", "VPull", "VPush", "HPull", "RearDelt", "Lateral"]);
    private static readonly DayDef LowerA = new("Lower Body A", ["Squat", "Hinge", "Lunge", "LegCurl", "Calves", "Core"]);
    private static readonly DayDef LowerB = new("Lower Body B", ["Hinge", "Squat", "Lunge", "LegCurl", "Calves", "Core"]);

    private static (string Split, List<DayDef> Days) BuildDays(UserGoalProfile p)
    {
        switch (p.Intensity)
        {
            case Intensities.Beginner:
                return ("3-Day Full Body", new List<DayDef>
                {
                    new DayDef("Full Body A", ["Squat", "HPush", "HPull", "Hinge", "Triceps", "Core"]),
                    new DayDef("Full Body B", ["Lunge", "VPush", "VPull", "LegCurl", "Biceps", "Core"]),
                    new DayDef("Full Body C", ["Squat", "IncPush", "HPull", "Hinge", "RearDelt", "Core"])
                });
            case Intensities.Intermediate:
                return ("4-Day Upper/Lower", new List<DayDef> { UpperA, LowerA, UpperB, LowerB });
            default:
                var days = new List<DayDef>
                {
                    new DayDef("Push Day", ["HPush", "IncPush", "VPush", "Lateral", "Triceps", "Fly"]),
                    new DayDef("Pull Day", ["VPull", "HPull", "RearDelt", "Biceps", "Core"]),
                    new DayDef("Leg Day", ["Squat", "Hinge", "Lunge", "LegCurl", "Calves", "Core"]),
                    UpperA,
                    LowerB
                };
                if (p.Goal is Goals.WeightLoss or Goals.Endurance)
                {
                    days.Add(new DayDef("Conditioning & Core", ["Lunge", "Hinge", "Core", "Calves"]));
                    return ("6-Day Push/Pull/Legs + Upper/Lower + Conditioning", days);
                }
                return ("5-Day Push/Pull/Legs + Upper/Lower", days);
        }
    }

    private static (int Sets, string Reps, int RestSeconds) Prescribe(string goal, string intensity, bool compound)
    {
        var beginner = intensity == Intensities.Beginner;
        var advanced = intensity == Intensities.Advanced;
        return goal switch
        {
            Goals.Strength => compound ? (advanced ? 5 : 4, "4-6", beginner ? 120 : 180) : (3, "8-10", 90),
            Goals.MuscleGain => compound ? (beginner ? 3 : 4, "8-10", 90) : (3, "10-12", 60),
            Goals.WeightLoss => compound ? (beginner ? 3 : 4, "12-15", 60) : (3, "12-15", 45),
            _ => (3, "15-20", 45)
        };
    }

    private static int Mod(int x, int n) => ((x % n) + n) % n;

    public (WorkoutPlan Plan, List<WorkoutExercise> Exercises) Generate(UserGoalProfile profile, int variant = 0)
    {
        var (split, days) = BuildDays(profile);
        var plan = new WorkoutPlan
        {
            ProfileId = profile.Id,
            Name = $"{profile.Goal}: {split}",
            SplitName = split,
            DaysPerWeek = days.Count,
            DurationWeeks = profile.DurationWeeks,
            StartedAt = DateTime.UtcNow
        };

        var list = new List<WorkoutExercise>();
        // Heavy lifters get the barbell options first; everyone else starts with the friendliest option.
        var barbellFirst = profile.Goal == Goals.Strength && profile.Intensity != Intensities.Beginner;

        for (var d = 0; d < days.Count; d++)
        {
            var order = 0;
            foreach (var slot in days[d].Slots)
            {
                var pattern = Patterns[slot];
                var step = variant + d;
                var idx = barbellFirst ? Mod(-1 - step, pattern.Items.Length) : Mod(step, pattern.Items.Length);
                var item = pattern.Items[idx];
                var (sets, reps, rest) = Prescribe(profile.Goal, profile.Intensity, pattern.Compound);

                list.Add(new WorkoutExercise
                {
                    PlanId = plan.Id,
                    DayNumber = d + 1,
                    DayLabel = days[d].Label,
                    OrderIndex = order++,
                    Name = item.Name,
                    MuscleGroup = pattern.Muscle,
                    Sets = sets,
                    Reps = item.Reps ?? reps,
                    RestSeconds = item.Reps is null ? rest : 45,
                    Instructions = item.How
                });
            }

            if (profile.Goal == Goals.WeightLoss)
            {
                list.Add(Finisher(plan.Id, d + 1, days[d].Label, order,
                    "Incline Treadmill Intervals", "10 rounds: 30 sec fast / 60 sec easy",
                    "Set the treadmill to a 5–8% incline. Push hard for 30 seconds, then walk for 60. Keep the effort high but form tidy."));
            }
            else if (profile.Goal == Goals.Endurance)
            {
                list.Add(Finisher(plan.Id, d + 1, days[d].Label, order,
                    "Steady-State Cardio (Bike or Row)", "15-20 min at a conversational pace",
                    "Hold a pace where you can speak in short sentences. Build toward the longer end over the weeks."));
            }
        }

        return (plan, list);
    }

    private static WorkoutExercise Finisher(Guid planId, int day, string label, int order, string name, string reps, string how) => new()
    {
        PlanId = planId,
        DayNumber = day,
        DayLabel = label,
        OrderIndex = order,
        Name = name,
        MuscleGroup = "Conditioning",
        Sets = 1,
        Reps = reps,
        RestSeconds = 0,
        Instructions = how,
        IsConditioning = true
    };
}
