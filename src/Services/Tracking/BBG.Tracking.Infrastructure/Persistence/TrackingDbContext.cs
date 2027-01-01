using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Messaging.Outbox.EntityFrameworkCore;
using BBG.Tracking.Domain;
using Microsoft.EntityFrameworkCore;

namespace BBG.Tracking.Infrastructure.Persistence;

public sealed class TrackingDbContext(DbContextOptions<TrackingDbContext> options) : DbContext(options), IUnitOfWork
{
    public DbSet<RideSession> Sessions => Set<RideSession>();
    public DbSet<RiderPosition> Positions => Set<RiderPosition>();
    public DbSet<SosAlert> Alerts => Set<SosAlert>();
    public DbSet<RiderOut> RidersOut => Set<RiderOut>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("tracking");
        modelBuilder.AddOutboxMessages();

        modelBuilder.Entity<RideSession>(b =>
        {
            b.ToTable("ride_sessions");
            b.HasKey(x => x.RideId);
            b.Property(x => x.RideId).ValueGeneratedNever();
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
            b.Ignore(x => x.IsLive);
            b.Property<uint>("Version").IsRowVersion();
        });

        modelBuilder.Entity<RiderPosition>(b =>
        {
            b.ToTable("rider_positions");
            // One row per rider per ride: the latest fix only, updated in place.
            b.HasKey(x => new { x.RideId, x.MemberId });
            b.Property(x => x.DisplayName).HasMaxLength(80).IsRequired();
            b.Property<uint>("Version").IsRowVersion();
        });

        modelBuilder.Entity<RiderOut>(b =>
        {
            b.ToTable("riders_out");
            b.HasKey(x => x.MemberId);
            b.Property(x => x.MemberId).ValueGeneratedNever();
            b.Property(x => x.DisplayName).HasMaxLength(80).IsRequired();
            b.Property(x => x.DestinationName).HasMaxLength(RiderOut.MaxDestinationLength);
            b.HasIndex(x => x.ReceivedAt);
        });

        modelBuilder.Entity<SosAlert>(b =>
        {
            b.ToTable("sos_alerts");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.MemberName).HasMaxLength(80).IsRequired();
            b.Property(x => x.Message).HasMaxLength(SosAlert.MaxMessageLength);
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(15);
            b.Property(x => x.AcknowledgedByName).HasMaxLength(80);
            b.Property(x => x.ResolvedByName).HasMaxLength(80);
            b.Ignore(x => x.IsResolved);
            b.Property<uint>("Version").IsRowVersion();

            b.HasIndex(x => new { x.RideId, x.Status });
            // Safety net behind the use case: at most one unresolved alert per rider per ride, even if SOS is pressed twice at once.
            b.HasIndex(x => new { x.RideId, x.MemberId })
                .IsUnique()
                .HasFilter("\"Status\" <> 'Resolved'");
        });
    }

    Task IUnitOfWork.SaveChangesAsync(CancellationToken cancellationToken) => SaveChangesAsync(cancellationToken);
}
