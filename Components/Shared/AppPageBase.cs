using LevelUp.Services;
using Microsoft.AspNetCore.Components;

namespace LevelUp.Components.Shared;

/// <summary>Base class for pages: loads shared state once and re-renders whenever it changes.</summary>
public abstract class AppPageBase : ComponentBase, IDisposable
{
    [Inject] protected AppStateService State { get; set; } = default!;

    protected override async Task OnInitializedAsync()
    {
        State.Changed += HandleChanged;
        await State.EnsureLoadedAsync();
    }

    private void HandleChanged() => _ = InvokeAsync(StateHasChanged);

    public virtual void Dispose() => State.Changed -= HandleChanged;
}
