using BBG.BuildingBlocks.Common.Results;
using BBG.Tracking.Application.Abstractions;
using BBG.Tracking.Domain;

namespace BBG.Tracking.UnitTests;

internal sealed class FakeRosters : IRideRosterProvider
{
    public Dictionary<Guid, RideRoster> Rosters { get; } = [];
    public bool Down { get; set; }

    public Task<Result<RideRoster?>> GetAsync(Guid rideId, CancellationToken cancellationToken) =>
        Task.FromResult(Down
            ? Result<RideRoster?>.Failure(TrackingErrors.DependencyUnavailable("rides"))
            : Result<RideRoster?>.Success(Rosters.GetValueOrDefault(rideId)));
}

internal sealed class InMemorySessions : IRideSessionRepository
{
    public Dictionary<Guid, RideSession> Items { get; } = [];
    public Task<RideSession?> GetAsync(Guid rideId, CancellationToken cancellationToken) => Task.FromResult(Items.GetValueOrDefault(rideId));
    public void Add(RideSession session) => Items[session.RideId] = session;
}

internal sealed class InMemoryPositions : IRiderPositionRepository
{
    public List<RiderPosition> Items { get; } = [];
    public Task<RiderPosition?> GetAsync(Guid rideId, Guid memberId, CancellationToken cancellationToken) =>
        Task.FromResult(Items.SingleOrDefault(p => p.RideId == rideId && p.MemberId == memberId));
    public Task<IReadOnlyList<RiderPosition>> ListForRideAsync(Guid rideId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RiderPosition>>(Items.Where(p => p.RideId == rideId).ToList());
    public Func<Guid, bool> IsLive { get; set; } = _ => true;
    public Task<IReadOnlyList<RiderPosition>> ListSilentOnLiveRidesAsync(DateTimeOffset heardAfter, DateTimeOffset heardBefore, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RiderPosition>>(Items.Where(p => IsLive(p.RideId) && p.ReceivedAt > heardAfter && p.ReceivedAt <= heardBefore
            && p.SharingStoppedAt is null && p.OverdueSince is null).ToList());
    public void Add(RiderPosition position) => Items.Add(position);
    public Task DeleteForRideAsync(Guid rideId, CancellationToken cancellationToken) { Items.RemoveAll(p => p.RideId == rideId); return Task.CompletedTask; }
}

internal sealed class InMemoryAlerts : ISosAlertRepository
{
    public List<SosAlert> Items { get; } = [];
    public Task<SosAlert?> GetAsync(Guid alertId, CancellationToken cancellationToken) => Task.FromResult(Items.SingleOrDefault(a => a.Id == alertId));
    public Task<SosAlert?> FindUnresolvedAsync(Guid rideId, Guid memberId, CancellationToken cancellationToken) =>
        Task.FromResult(Items.SingleOrDefault(a => a.RideId == rideId && a.MemberId == memberId && !a.IsResolved));
    public Task<IReadOnlyList<SosAlert>> ListUnresolvedForRideAsync(Guid rideId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<SosAlert>>(Items.Where(a => a.RideId == rideId && !a.IsResolved).ToList());
    public void Add(SosAlert alert) => Items.Add(alert);
}

internal sealed class RecordingFeed : ILiveRideFeed
{
    public List<object> Pushed { get; } = [];
    public Task SessionChangedAsync(RideSessionDto session, CancellationToken cancellationToken) { Pushed.Add(session); return Task.CompletedTask; }
    public Task PositionsChangedAsync(Guid rideId, IReadOnlyList<RiderPositionDto> positions, CancellationToken cancellationToken) { Pushed.AddRange(positions); return Task.CompletedTask; }
    public Task SosChangedAsync(SosAlertDto alert, CancellationToken cancellationToken) { Pushed.Add(alert); return Task.CompletedTask; }
}
