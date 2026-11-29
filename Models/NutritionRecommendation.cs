namespace LevelUp.Models;

/// <summary>Calculated on demand from the profile; not stored in the database.</summary>
public class NutritionRecommendation
{
    public int Bmr { get; set; }
    public int Maintenance { get; set; }
    public int TargetCalories { get; set; }
    public int Adjustment { get; set; }

    public int ProteinG { get; set; }
    public int CarbsG { get; set; }
    public int FatG { get; set; }
    public int ProteinPct { get; set; }
    public int CarbsPct { get; set; }
    public int FatPct { get; set; }

    public double WaterLiters { get; set; }
    public double ExpectedChangeKg { get; set; }
    public string PaceNote { get; set; } = "";
    public string Focus { get; set; } = "";

    public List<MealIdea> Meals { get; set; } = [];
}

public class MealIdea
{
    public string Name { get; set; } = "";
    public string Timing { get; set; } = "";
    public int Calories { get; set; }
    public int ProteinG { get; set; }
    public string[] Foods { get; set; } = [];
}
