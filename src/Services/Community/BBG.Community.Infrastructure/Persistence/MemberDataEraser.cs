using BBG.Community.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace BBG.Community.Infrastructure.Persistence;

/// <summary>Set-based deletes in one transaction; child rows (photos, images) go with their parents by foreign-key cascade.</summary>
internal sealed class MemberDataEraser(CommunityDbContext db) : IMemberDataEraser
{
    public async Task EraseAsync(Guid memberId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Photos.Where(x => x.UploadedBy == memberId).ExecuteDeleteAsync(cancellationToken);
        await db.Stories.Where(x => x.AuthorId == memberId).ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
