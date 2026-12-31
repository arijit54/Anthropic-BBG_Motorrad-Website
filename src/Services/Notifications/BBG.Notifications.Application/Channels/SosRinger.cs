using BBG.Notifications.Application.Abstractions;
using BBG.Notifications.Domain;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace BBG.Notifications.Application.Channels;

/// <summary>
/// Keeps an SOS ringing until someone responds. The Android app loops the alarm by itself after one push;
/// browsers and iPhones make one sound per push, so they are pushed again every <see cref="Interval"/>.
/// After <see cref="Limit"/> with no response every phone goes quiet and says so.
/// <para>
/// Kept in memory: the first alert, the inbox and the "someone is responding" message go through the broker
/// and survive a restart; only the repeats for browsers and iPhones would end early.
/// </para>
/// </summary>
public sealed class SosRinger(IServiceScopeFactory scopes, TimeProvider clock, ILogger<SosRinger> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan Limit = TimeSpan.FromMinutes(10);

    private sealed record Ring(IReadOnlyList<Guid> MemberIds, string Title, PushContent Content, DateTimeOffset Until)
    {
        public DateTimeOffset NextAt { get; set; }
    }

    private readonly Dictionary<Guid, Ring> _ringing = [];
    private readonly Dictionary<Guid, DateTimeOffset> _stopped = [];
    // Held while a round is sent, so once SilenceAsync returns no more ringing goes out for that alert.
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <returns>False when it must not ring: already answered, or the alert is old news (delivered late).</returns>
    public async Task<bool> RingAsync(Guid alertId, DateTimeOffset raisedAt, IReadOnlyList<Guid> memberIds, string title, PushContent content, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var now = clock.GetUtcNow();
            // Answered since it was raised. (An old alert can be raised again after an answer.)
            if (_stopped.TryGetValue(alertId, out var stoppedAt) && stoppedAt >= raisedAt || now >= raisedAt + Limit) return false;
            _ringing[alertId] = new Ring(memberIds, title, content, raisedAt + Limit) { NextAt = now + Interval };
            return true;
        }
        finally { _gate.Release(); }
    }

    public async Task SilenceAsync(Guid alertId, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            _ringing.Remove(alertId);
            _stopped[alertId] = clock.GetUtcNow();
        }
        finally { _gate.Release(); }
    }

    /// <summary>Sends whatever is due now.</summary>
    public async Task TickAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var now = clock.GetUtcNow();
            foreach (var (id, at) in _stopped.ToList()) if (now - at > Limit) _stopped.Remove(id); // older alerts don't ring anyway

            foreach (var (id, ring) in _ringing.ToList())
            {
                if (now >= ring.Until)
                {
                    _ringing.Remove(id);
                    var quiet = ring.Content with { Body = $"No one has responded yet. {ring.Content.Body}", Ring = false };
                    await PushAsync(ring, quiet, _ => true, cancellationToken);
                    logger.LogWarning("Nobody responded to SOS {AlertId} within {Limit}; phones stopped ringing", id, Limit);
                }
                else if (now >= ring.NextAt)
                {
                    ring.NextAt = now + Interval;
                    await PushAsync(ring, ring.Content, platform => platform != PushPlatform.Fcm, cancellationToken);
                }
            }
        }
        finally { _gate.Release(); }
    }

    private async Task PushAsync(Ring ring, PushContent content, Func<PushPlatform, bool> to, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var push = scope.ServiceProvider.GetRequiredService<PushNotificationChannel>();
        foreach (var memberId in ring.MemberIds)
        {
            try
            {
                // Devices are read each time: one that signed out or turned alerts off stops ringing.
                await push.PushAsync(memberId, ring.Title, content, NotificationCategory.SosRaised, to, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Ringing member {MemberId} again failed", memberId);
            }
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1), clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try { await TickAsync(stoppingToken); }
            catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogError(ex, "Ringing SOS alerts failed; trying again"); }
        }
    }
}
