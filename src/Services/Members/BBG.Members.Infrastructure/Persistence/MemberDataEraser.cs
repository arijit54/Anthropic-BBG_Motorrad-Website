using BBG.Members.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace BBG.Members.Infrastructure.Persistence;

/// <summary>Set-based deletes in one transaction; child rows (photos, images) go with their parents by foreign-key cascade.</summary>
internal sealed class MemberDataEraser(MembersDbContext db) : IMemberDataEraser
{
    public async Task EraseAsync(Guid memberId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.MotorcyclePhotos.Where(x => x.MemberId == memberId).ExecuteDeleteAsync(cancellationToken);
        await db.BikeLogs.Where(x => x.MemberId == memberId).ExecuteDeleteAsync(cancellationToken);
        await db.RideLogs.Where(x => x.MemberId == memberId).ExecuteDeleteAsync(cancellationToken);
        await db.Members.Where(x => x.Id == memberId).ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
