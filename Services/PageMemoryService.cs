using Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage;

namespace LevelUp.Services;

public sealed record WorkoutPageMemory(
    int Week,
    int Day,
    DateTime? SelectedDate = null,
    bool IsGuidedSession = false,
    int ExerciseIndex = 0);
public sealed record ProgressPageMemory(DateTime Date, double? Weight, string? Note);
public sealed record PlanPageMemory(
    string Goal,
    double? Weight,
    double? Target,
    double? Height,
    int? Age,
    string Sex,
    string Intensity,
    int Weeks,
    string TrainingNotes);
public sealed record CoachMessageMemory(string Role, string Content, bool IncludeInAi, bool IsLocal);
public sealed record CoachPageMemory(List<CoachMessageMemory> Messages);
public sealed record HomePageMemory(string? CoachTip, string? CoachEngine);
public sealed record NutritionPageMemory(string? MealIdeas);

public sealed class PageMemoryService
{
    private readonly ProtectedLocalStorage _storage;
    private readonly AuthService _auth;

    public PageMemoryService(ProtectedLocalStorage storage, AuthService auth)
    {
        _storage = storage;
        _auth = auth;
    }

    public async Task<T?> LoadAsync<T>(string page)
    {
        var stored = await _storage.GetAsync<T>(StorageKey(page));
        return stored.Success ? stored.Value : default;
    }

    public async Task SaveAsync<T>(string page, T value) where T : notnull
    {
        await _storage.SetAsync(StorageKey(page), value);
    }

    private string StorageKey(string page) =>
        $"levelup.page.{_auth.UserId?.ToString() ?? "anonymous"}.{page}";
}
