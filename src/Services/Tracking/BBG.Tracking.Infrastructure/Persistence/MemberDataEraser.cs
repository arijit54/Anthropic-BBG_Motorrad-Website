using BBG.Tracking.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace BBG.Tracking.Infrastructure.Persistence;

/// <summary>Set-based deletes in one transaction; child rows (photos, images) go with their parents by foreign-key cascade.</summary>
internal sealed class MemberDataEraser(TrackingDbContext db) : IMemberDataEraser
{
    public async Task EraseAsync(Guid memberId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Positions.Where(x => x.MemberId == memberId).ExecuteDeleteAsync(cancellationToken);
        await db.Alerts.Where(x => x.MemberId == memberId).ExecuteDeleteAsync(cancellationToken);
        await db.RidersOut.Where(x => x.MemberId == memberId).ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
