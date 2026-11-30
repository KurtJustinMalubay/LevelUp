namespace LevelUp.Services;

public enum ToastKind { Success, Error, Info }

public sealed record ToastNotification(Guid Id, string Message, ToastKind Kind);

public sealed class ToastService : IDisposable
{
    private readonly object _sync = new();
    private CancellationTokenSource? _dismissal;
    private ToastNotification? _current;

    public event Action? Changed;

    public ToastNotification? Current
    {
        get { lock (_sync) return _current; }
    }

    public void Show(string message, ToastKind kind = ToastKind.Info)
    {
        if (string.IsNullOrWhiteSpace(message))
            throw new ArgumentException("A toast message is required.", nameof(message));

        var notification = new ToastNotification(Guid.NewGuid(), message, kind);
        var dismissal = new CancellationTokenSource();
        CancellationTokenSource? previous;
        lock (_sync)
        {
            previous = _dismissal;
            _dismissal = dismissal;
            _current = notification;
        }
        previous?.Cancel();
        previous?.Dispose();
        Changed?.Invoke();
        _ = DismissAfterDelayAsync(notification.Id, dismissal);
    }

    public void Dismiss(Guid id)
    {
        CancellationTokenSource? dismissal;
        lock (_sync)
        {
            if (_current?.Id != id) return;
            _current = null;
            dismissal = _dismissal;
            _dismissal = null;
        }
        dismissal?.Cancel();
        dismissal?.Dispose();
        Changed?.Invoke();
    }

    private async Task DismissAfterDelayAsync(Guid id, CancellationTokenSource dismissal)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(5), dismissal.Token);
        }
        catch (OperationCanceledException) when (dismissal.IsCancellationRequested)
        {
            return;
        }

        lock (_sync)
        {
            if (_current?.Id != id || !ReferenceEquals(_dismissal, dismissal)) return;
            _current = null;
            _dismissal = null;
        }
        dismissal.Dispose();
        Changed?.Invoke();
    }

    public void Dispose()
    {
        CancellationTokenSource? dismissal;
        lock (_sync)
        {
            _current = null;
            dismissal = _dismissal;
            _dismissal = null;
        }
        dismissal?.Cancel();
        dismissal?.Dispose();
    }
}
