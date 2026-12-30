using BBG.BuildingBlocks.Common.Cqrs;
using BBG.Notifications.Domain;
using Microsoft.EntityFrameworkCore;

namespace BBG.Notifications.Infrastructure.Persistence;

public sealed class NotificationsDbContext(DbContextOptions<NotificationsDbContext> options) : DbContext(options), IUnitOfWork
{
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<PushDevice> PushDevices => Set<PushDevice>();
    public DbSet<AppRelease> AppReleases => Set<AppRelease>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("notifications");
        modelBuilder.Entity<Notification>(b =>
        {
            b.ToTable("notifications");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Category).HasConversion<string>().HasMaxLength(40);
            b.Property(x => x.Title).HasMaxLength(200).IsRequired();
            b.Property(x => x.Body).HasMaxLength(2000).IsRequired();
            b.HasIndex(x => new { x.SourceEventId, x.RecipientId }).IsUnique();
            b.HasIndex(x => new { x.RecipientId, x.CreatedAt });
        });
        modelBuilder.Entity<PushDevice>(b =>
        {
            b.ToTable("push_devices");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Platform).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.Token).HasMaxLength(PushDevice.MaxTokenLength).IsRequired();
            b.Property(x => x.P256dh).HasMaxLength(200);
            b.Property(x => x.Auth).HasMaxLength(100);
            b.HasIndex(x => x.Token).IsUnique();
            b.HasIndex(x => x.MemberId);
        });
        modelBuilder.Entity<AppRelease>(b =>
        {
            b.ToTable("app_releases");
            b.HasKey(x => x.Build);
            b.Property(x => x.Build).ValueGeneratedNever();
            b.Property(x => x.Version).HasMaxLength(AppRelease.MaxVersionLength).IsRequired();
        });
    }

    Task IUnitOfWork.SaveChangesAsync(CancellationToken cancellationToken) => SaveChangesAsync(cancellationToken);
}
