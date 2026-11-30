using LevelUp.Models;

namespace LevelUp.Services;

/// <summary>Mifflin-St Jeor BMR, activity-scaled TDEE, goal-based calorie pacing, macros, hydration and meal ideas.</summary>
public class NutritionService
{
    private const double KcalPerKg = 7700;

    public NutritionRecommendation Calculate(UserGoalProfile p)
    {
        var w = p.CurrentWeightKg;
        var sexOffset = p.Sex switch { Sexes.Male => 5.0, Sexes.Female => -161.0, _ => -78.0 };
        var bmr = 10 * w + 6.25 * p.HeightCm - 5 * p.Age + sexOffset;
        var activity = p.Intensity switch { Intensities.Beginner => 1.375, Intensities.Intermediate => 1.465, _ => 1.55 };
        var tdee = bmr * activity;

        var weeks = Math.Max(1, p.DurationWeeks);
        var delta = p.TargetWeightKg is double t ? t - w : 0;

        double adjustment = p.Goal switch
        {
            Goals.WeightLoss => -Math.Clamp(Math.Clamp(delta < 0 ? -delta / weeks : 0.5, 0.25, Math.Min(1.0, w * 0.01)) * KcalPerKg / 7, 250, 750),
            Goals.MuscleGain => Math.Clamp(Math.Clamp(delta > 0 ? delta / weeks : 0.25, 0.1, w * 0.005) * KcalPerKg / 7, 150, 450),
            Goals.Strength => 150,
            _ => 0
        };

        var floor = p.Sex switch { Sexes.Male => 1500, Sexes.Female => 1200, _ => 1350 };
        var target = Math.Round((tdee + adjustment) / 10) * 10;
        if (p.Goal == Goals.WeightLoss) target = Math.Max(target, floor);
        adjustment = target - tdee;

        var proteinPerKg = p.Goal switch
        {
            Goals.WeightLoss => p.Intensity == Intensities.Advanced ? 2.2 : 2.0,
            Goals.MuscleGain => 2.0,
            Goals.Strength => 1.8,
            _ => 1.6
        };
        var protein = Math.Round(w * proteinPerKg);
        var fat = Math.Round(Math.Max(w * 0.7, target * 0.27 / 9));
        var carbs = Math.Max(100, Math.Round((target - protein * 4 - fat * 9) / 4));

        var totalKcal = protein * 4 + carbs * 4 + fat * 9;
        var proteinPct = (int)Math.Round(protein * 4 / totalKcal * 100);
        var fatPct = (int)Math.Round(fat * 9 / totalKcal * 100);

        var water = Math.Round((w * 0.033 + p.Intensity switch { Intensities.Beginner => 0.3, Intensities.Intermediate => 0.5, _ => 0.7 }) * 10) / 10;

        var expected = Math.Round(adjustment * 7 * weeks / KcalPerKg * 10) / 10;
        var rec = new NutritionRecommendation
        {
            Bmr = (int)Math.Round(bmr),
            Maintenance = (int)Math.Round(tdee),
            TargetCalories = (int)target,
            Adjustment = (int)Math.Round(adjustment),
            ProteinG = (int)protein,
            CarbsG = (int)carbs,
            FatG = (int)fat,
            ProteinPct = proteinPct,
            FatPct = fatPct,
            CarbsPct = 100 - proteinPct - fatPct,
            WaterLiters = water,
            ExpectedChangeKg = expected,
            PaceNote = PaceNote(p, delta, expected, weeks),
            Focus = p.Goal switch
            {
                Goals.WeightLoss => "Keep protein high to protect muscle while you eat slightly under maintenance.",
                Goals.MuscleGain => "A small surplus and high protein give your training room to build muscle without excess fat.",
                Goals.Strength => "Eat a little above maintenance and keep carbs around training so heavy sets stay strong.",
                _ => "Prioritise carbohydrates around sessions to fuel longer work and recover faster."
            }
        };
        rec.Meals = BuildMeals(p.Goal, rec);
        return rec;
    }

    private static string PaceNote(UserGoalProfile p, double delta, double expected, int weeks)
    {
        if (p.Goal is Goals.Strength or Goals.Endurance || expected == 0)
            return "Your target keeps weight roughly stable, so training progress is the main measure.";

        var direction = expected < 0 ? "lose" : "gain";
        var note = $"At this pace you could {direction} about {Math.Abs(expected):0.#} kg over {weeks} weeks.";
        var matches = (expected < 0 && delta < 0) || (expected > 0 && delta > 0);
        if (matches && Math.Abs(expected) < Math.Abs(delta) * 0.9)
            note += $" Your target is {Math.Abs(delta):0.#} kg away, so it may need a longer timeline to stay safe.";
        return note;
    }

    private static List<MealIdea> BuildMeals(string goal, NutritionRecommendation r)
    {
        var style = goal switch { Goals.WeightLoss => 0, Goals.Endurance => 2, _ => 1 };

        string[][][] foods =
        [
            // Lean
            [
                ["3-egg omelette with spinach and tomato", "1 slice whole-grain toast", "A cup of berries or a small banana"],
                ["1 banana", "Plain Greek yogurt or a small bowl of oats"],
                ["Protein shake made with milk or water", "1 piece of fruit"],
                ["Grilled chicken breast or fish (150–200 g)", "1 cup cooked brown rice", "Large portion of mixed vegetables"],
                ["Baked fish or firm tofu (150–200 g)", "Steamed sweet potato (camote)", "Stir-fried greens"],
                ["Cottage cheese or yogurt", "A small handful of nuts", "1–2 boiled eggs"]
            ],
            // Build
            [
                ["3–4 scrambled eggs", "Oats cooked in milk with a banana", "Toast with peanut butter"],
                ["2 slices of bread with peanut butter and honey", "1 banana"],
                ["Protein shake with milk", "1½ cups cooked white rice with chicken or tuna"],
                ["Chicken thigh or lean beef (200 g)", "1½–2 cups cooked rice", "Vegetables cooked in olive oil"],
                ["Salmon, milkfish (bangus) or lean pork (200 g)", "Potatoes or pasta", "Side salad with olive oil"],
                ["Milk and a peanut butter sandwich", "Mixed nuts and dried fruit", "Tuna on crackers"]
            ],
            // Endurance
            [
                ["Oatmeal with banana, honey and milk", "2 eggs", "Orange or other fruit"],
                ["Banana with toast and honey", "Small cup of yogurt"],
                ["Chocolate milk or a protein shake", "Rice with chicken or fish"],
                ["Tuna or chicken rice bowl (2 cups cooked rice)", "Vegetables", "Piece of fruit"],
                ["Fish with rice or potatoes", "Steamed vegetables", "Yogurt or fruit for dessert"],
                ["Dried fruit and nuts", "Yogurt with granola", "Rice cakes with peanut butter"]
            ]
        ];

        (string Name, string Timing, double Kcal, double Protein)[] shape =
        [
            ("Breakfast", "Within an hour of waking", 0.25, 0.25),
            ("Pre-workout", "30–60 minutes before training", 0.10, 0.05),
            ("Post-workout", "Within an hour after training", 0.15, 0.20),
            ("Lunch", "Midday", 0.25, 0.25),
            ("Dinner", "Evening, 2–3 hours before bed", 0.20, 0.20),
            ("Snacks", "Between meals as needed", 0.05, 0.05)
        ];

        return shape.Select((s, i) => new MealIdea
        {
            Name = s.Name,
            Timing = s.Timing,
            Calories = (int)(Math.Round(r.TargetCalories * s.Kcal / 5) * 5),
            ProteinG = (int)Math.Round(r.ProteinG * s.Protein),
            Foods = foods[style][i]
        }).ToList();
    }
}
