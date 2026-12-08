using BBG.Gear.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace BBG.Gear.Infrastructure.Persistence;

/// <summary>Set-based deletes in one transaction; child rows (photos, images) go with their parents by foreign-key cascade.</summary>
internal sealed class MemberDataEraser(GearDbContext db) : IMemberDataEraser
{
    public async Task EraseAsync(Guid memberId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Interests.Where(x => x.MemberId == memberId).ExecuteDeleteAsync(cancellationToken);
        await db.Listings.Where(x => x.OwnerId == memberId).ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
