using BBG.Web.UI.Api;

namespace BBG.Web.UI.Tracking;

/// <summary>
/// What the live map shows: a REST snapshot, kept current by the hub's pushes. Pure state, no I/O,
/// so the merge rules are testable. Pushes can arrive late or twice; a rider only moves forward in time.
/// </summary>
public sealed class LiveRideView
{
    /// <summary>A rider whose last fix is older than this is shown as "last seen".</summary>
    public static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(2);

    private readonly Dictionary<Guid, LiveRider> _riders = [];
    private readonly Dictionary<Guid, SosAlert> _alerts = [];

    public LiveRideView(LiveRide snapshot) => Reset(snapshot);

    public Guid RideId { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public Guid LeaderId { get; private set; }
    public bool IAmLeader { get; private set; }
    public LiveSession? Session { get; private set; }

    public bool IsLive => Session?.IsLive == true;

    /// <summary>Leader first, then by name.</summary>
    public IReadOnlyList<LiveRider> Riders =>
        _riders.Values.OrderByDescending(r => r.IsLeader).ThenBy(r => r.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();

    /// <summary>Unresolved alerts, newest first.</summary>
    public IReadOnlyList<SosAlert> OpenAlerts => _alerts.Values.OrderByDescending(a => a.RaisedAt).ToList();

    public SosAlert? OpenAlertOf(Guid memberId) => _alerts.Values.FirstOrDefault(a => a.MemberId == memberId);

    /// <summary>Silent for so long that someone should check on them. The service tells the leader after the same time.</summary>
    public static readonly TimeSpan OverdueAfter = TimeSpan.FromMinutes(30);

    public static bool IsOverdue(LiveRider rider, DateTimeOffset now) => !rider.SharingStopped && now - rider.RecordedAt > OverdueAfter;

    /// <summary>What is on the page now, to keep on the phone.</summary>
    public LiveRide ToSnapshot() => new(RideId, Title, LeaderId, IAmLeader, Session, Riders, OpenAlerts);

    public static bool IsStale(LiveRider rider, DateTimeOffset now) => now - rider.RecordedAt > StaleAfter;

    /// <summary>Replaces everything with a fresh snapshot (first load, and after every reconnect).</summary>
    public void Reset(LiveRide snapshot)
    {
        (RideId, Title, LeaderId, IAmLeader, Session) = (snapshot.RideId, snapshot.Title, snapshot.LeaderId, snapshot.IsLeader, snapshot.Session);
        _riders.Clear();
        foreach (var rider in snapshot.Riders) _riders[rider.MemberId] = rider;
        _alerts.Clear();
        foreach (var alert in snapshot.OpenAlerts) _alerts[alert.Id] = alert;
    }

    public void Apply(LiveSession session)
    {
        if (session.RideId != RideId) return;
        Session = session;
        // The service deletes every position when tracking ends; mirror that.
        if (!session.IsLive) _riders.Clear();
    }

    public void Apply(IEnumerable<LiveRider> positions)
    {
        foreach (var position in positions)
        {
            if (!_riders.TryGetValue(position.MemberId, out var known) || position.RecordedAt >= known.RecordedAt)
            {
                _riders[position.MemberId] = position;
            }
        }
    }

    public void Apply(SosAlert alert)
    {
        if (alert.RideId != RideId) return;
        if (_alerts.TryGetValue(alert.Id, out var known) && known.UpdatedAt > alert.UpdatedAt) return; // an older push

        if (alert.Status == "Resolved") _alerts.Remove(alert.Id);
        else _alerts[alert.Id] = alert;
    }
}
