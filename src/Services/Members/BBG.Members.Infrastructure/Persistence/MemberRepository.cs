using BBG.Members.Application.Abstractions;
using BBG.Members.Domain;
using Microsoft.EntityFrameworkCore;

namespace BBG.Members.Infrastructure.Persistence;

internal sealed class MemberRepository(MembersDbContext db) : IMemberRepository
{
    public Task<Member?> GetAsync(Guid memberId, CancellationToken cancellationToken) =>
        db.Members.SingleOrDefaultAsync(m => m.Id == memberId, cancellationToken);

    public Task<bool> ExistsAsync(Guid memberId, CancellationToken cancellationToken) =>
        db.Members.AnyAsync(m => m.Id == memberId, cancellationToken);

    public Task<bool> HandleTakenAsync(string handle, Guid exceptMemberId, CancellationToken cancellationToken) =>
        db.Members.AnyAsync(m => m.Handle == handle && m.Id != exceptMemberId, cancellationToken);

    public void Add(Member member) => db.Members.Add(member);
}

internal sealed class BikeLogRepository(MembersDbContext db) : IBikeLogRepository
{
    // Split: together, every fill-up would come once per reminder.
    public Task<BikeLog?> GetAsync(Guid motorcycleId, CancellationToken cancellationToken) =>
        db.BikeLogs.AsSplitQuery().SingleOrDefaultAsync(l => l.Id == motorcycleId, cancellationToken);

    public async Task<IReadOnlyList<BikeLog>> ListAsync(Guid memberId, CancellationToken cancellationToken) =>
        await db.BikeLogs.AsNoTracking().AsSplitQuery().Where(l => l.MemberId == memberId).ToListAsync(cancellationToken);

    public void Add(BikeLog log) => db.BikeLogs.Add(log);
    public void Remove(BikeLog log) => db.BikeLogs.Remove(log);
}

internal sealed class RideLogRepository(MembersDbContext db) : IRideLogRepository
{
    public Task<RideLog?> GetAsync(Guid id, CancellationToken cancellationToken) => db.RideLogs.SingleOrDefaultAsync(r => r.Id == id, cancellationToken);

    public Task<bool> OverlapsAsync(Guid memberId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
        db.RideLogs.AnyAsync(r => r.MemberId == memberId && r.StartedAt < to.ToUniversalTime() && r.EndedAt > from.ToUniversalTime(), cancellationToken);

    public void Add(RideLog log) => db.RideLogs.Add(log);
    public void Remove(RideLog log) => db.RideLogs.Remove(log);
}

internal sealed class MotorcyclePhotoStore(MembersDbContext db) : IMotorcyclePhotoStore
{
    public void Add(IEnumerable<MotorcyclePhoto> photos) => db.MotorcyclePhotos.AddRange(photos);

    // A rare action (a rider replacing or removing a bike's photo), so loading the two rows is fine.
    public async Task RemoveAsync(Guid photoId, CancellationToken cancellationToken) =>
        db.MotorcyclePhotos.RemoveRange(await db.MotorcyclePhotos.Where(p => p.PhotoId == photoId).ToListAsync(cancellationToken));
}
