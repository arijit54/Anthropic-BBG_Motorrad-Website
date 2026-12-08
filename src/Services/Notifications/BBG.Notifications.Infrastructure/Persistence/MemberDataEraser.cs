using BBG.Notifications.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace BBG.Notifications.Infrastructure.Persistence;

/// <summary>Set-based deletes in one transaction; child rows (photos, images) go with their parents by foreign-key cascade.</summary>
internal sealed class MemberDataEraser(NotificationsDbContext db) : IMemberDataEraser
{
    public async Task EraseAsync(Guid memberId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Notifications.Where(x => x.RecipientId == memberId).ExecuteDeleteAsync(cancellationToken);
        await db.PushDevices.Where(x => x.MemberId == memberId).ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
