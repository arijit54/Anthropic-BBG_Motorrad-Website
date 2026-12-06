namespace BBG.Mobile.Services;

/// <summary>
/// Hands the path from a tapped notification to the Blazor pages. The tap can arrive before the
/// pages are ready (the app was closed), so the latest link waits until someone listens.
/// </summary>
public static class PushLinks
{
    private static readonly Lock Gate = new();
    private static Func<string, Task>? _listener;
    private static string? _pending;

    public static void Publish(string? link)
    {
        if (string.IsNullOrWhiteSpace(link)) return;
        Func<string, Task>? listener;
        lock (Gate)
        {
            listener = _listener;
            if (listener is null) _pending = link;
        }
        if (listener is not null) MainThread.BeginInvokeOnMainThread(() => _ = listener(link));
    }

    public static void Listen(Func<string, Task> listener)
    {
        string? pending;
        lock (Gate)
        {
            _listener = listener;
            (pending, _pending) = (_pending, null);
        }
        if (pending is not null) MainThread.BeginInvokeOnMainThread(() => _ = listener(pending));
    }
}
