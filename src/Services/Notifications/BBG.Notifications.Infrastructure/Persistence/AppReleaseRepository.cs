using BBG.Notifications.Application.Abstractions;
using BBG.Notifications.Domain;
using Microsoft.EntityFrameworkCore;

namespace BBG.Notifications.Infrastructure.Persistence;

internal sealed class AppReleaseRepository(NotificationsDbContext db) : IAppReleaseRepository
{
    public async Task<bool> TryClaimAsync(AppRelease release, CancellationToken cancellationToken)
    {
        if (await db.AppReleases.AnyAsync(r => r.Build >= release.Build, cancellationToken)) return false;
        // The primary key decides between two requests at the same moment.
        return await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO notifications.app_releases ("Build", "Version", "AnnouncedAt")
            VALUES ({release.Build}, {release.Version}, {release.AnnouncedAt}) ON CONFLICT DO NOTHING
            """, cancellationToken) == 1;
    }

    public Task ReleaseClaimAsync(AppRelease release, CancellationToken cancellationToken) =>
        db.AppReleases.Where(r => r.Build == release.Build).ExecuteDeleteAsync(cancellationToken);
}
