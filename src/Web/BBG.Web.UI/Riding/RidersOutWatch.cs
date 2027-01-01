using BBG.Web.UI.Api;
using Microsoft.JSInterop;

namespace BBG.Web.UI.Riding;

/// <summary>Who is out riding now, asked again every few seconds while a page shows it and the screen is on.</summary>
public sealed class RidersOutWatch(IRidersOutApi api, IJSRuntime js) : IDisposable
{
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(15), WhenNobody = TimeSpan.FromSeconds(30);
    private readonly CancellationTokenSource _stop = new();

    /// <summary>Null until the first answer.</summary>
    public IReadOnlyList<RiderOut>? Riders { get; private set; }
    public string? Problem { get; private set; }

    public async Task RunAsync(Action changed)
    {
        try
        {
            await using var page = await js.InvokeAsync<IJSObjectReference>("import", _stop.Token, "./_content/BBG.Web.UI/js/page-visible.js");
            using var timer = new PeriodicTimer(Every);
            do
            {
                if (!await page.InvokeAsync<bool>("visible", _stop.Token)) continue;
                var answer = await api.ListAsync(_stop.Token);
                if (_stop.IsCancellationRequested) return;
                (Riders, Problem) = (answer.Value ?? Riders, answer.Error);
                changed();
                timer.Period = Riders is { Count: 0 } ? WhenNobody : Every;
            } while (await timer.WaitForNextTickAsync(_stop.Token));
        }
        catch (Exception ex) when (ex is OperationCanceledException or JSException or JSDisconnectedException) { }
    }

    public void Dispose() => _stop.Cancel();
}
