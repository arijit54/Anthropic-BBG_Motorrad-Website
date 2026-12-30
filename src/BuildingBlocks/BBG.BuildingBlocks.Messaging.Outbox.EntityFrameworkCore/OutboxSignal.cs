namespace BBG.BuildingBlocks.Messaging.Outbox.EntityFrameworkCore;

/// <summary>Tells the dispatcher that this process is about to commit an outbox message, so it need not keep asking the database.</summary>
internal sealed class OutboxSignal
{
    private readonly SemaphoreSlim _pulse = new(0, 1);

    public void Pulse()
    {
        try { _pulse.Release(); }
        catch (SemaphoreFullException) { /* already signalled */ }
    }

    /// <returns>True when signalled, false when <paramref name="timeout"/> passed first.</returns>
    public Task<bool> WaitAsync(TimeSpan timeout, CancellationToken cancellationToken) => _pulse.WaitAsync(timeout, cancellationToken);
}
