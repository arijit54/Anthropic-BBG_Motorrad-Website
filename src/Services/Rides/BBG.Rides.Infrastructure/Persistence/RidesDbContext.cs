using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Messaging.Outbox.EntityFrameworkCore;
using BBG.Rides.Domain;
using Microsoft.EntityFrameworkCore;

namespace BBG.Rides.Infrastructure.Persistence;

public sealed class RidesDbContext(DbContextOptions<RidesDbContext> options) : DbContext(options), IUnitOfWork
{
    public DbSet<Ride> Rides => Set<Ride>();
    public DbSet<RidePoster> RidePosters => Set<RidePoster>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("rides");
        modelBuilder.AddOutboxMessages();

        modelBuilder.Entity<Ride>(b =>
        {
            b.ToTable("rides");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Title).HasMaxLength(120).IsRequired();
            b.Property(x => x.Description).HasMaxLength(4000);
            b.Property(x => x.MeetingPoint).HasMaxLength(200).IsRequired();
            b.Property(x => x.Destination).HasMaxLength(200).IsRequired();
            b.Property(x => x.CancellationReason).HasMaxLength(500);
            b.Property(x => x.Difficulty).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.RouteSource).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.Category).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.RouteGeometry).HasMaxLength(RideRoute.MaxGeometryLength);
            b.Ignore(x => x.SeatsAvailable);
            b.HasIndex(x => new { x.Status, x.StartsAt });

            // PostgreSQL xmin system column as optimistic concurrency token.
            b.Property<uint>("Version").IsRowVersion();

            b.OwnsMany(x => x.Reservations, r =>
            {
                r.ToTable("seat_reservations");
                r.WithOwner().HasForeignKey("RideId");
                r.HasKey(x => x.RegistrationId);
                r.Property(x => x.RegistrationId).ValueGeneratedNever();
                r.HasIndex("RideId", nameof(SeatReservation.MemberId)).IsUnique();
            });
            b.Navigation(x => x.Reservations).UsePropertyAccessMode(PropertyAccessMode.Field);

            b.OwnsMany(x => x.Waitlist, w =>
            {
                w.ToTable("ride_waitlist");
                w.WithOwner().HasForeignKey("RideId");
                w.HasKey(x => x.RegistrationId);
                w.Property(x => x.RegistrationId).ValueGeneratedNever();
                w.HasIndex("RideId", nameof(WaitlistEntry.MemberId)).IsUnique();
            });
            b.Navigation(x => x.Waitlist).UsePropertyAccessMode(PropertyAccessMode.Field);

            // The stops are always read and written with their ride, in order: one JSON column keeps them together.
            b.OwnsMany(x => x.Stops, s =>
            {
                s.ToJson("stops");
                s.Property(x => x.Name).HasMaxLength(RouteStop.MaxNameLength);
                s.Property(x => x.Kind).HasConversion<string>();
            });
            b.Navigation(x => x.Stops).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        modelBuilder.Entity<RidePoster>(b =>
        {
            b.ToTable("ride_posters");
            b.HasKey(x => new { x.PosterId, x.Variant });
            b.Property(x => x.Variant).HasConversion<string>().HasMaxLength(10);
            b.Property(x => x.ContentType).HasMaxLength(20).IsRequired();
            b.Property(x => x.Data).IsRequired();
            b.HasIndex(x => x.RideId);
        });
    }

    Task IUnitOfWork.SaveChangesAsync(CancellationToken cancellationToken) => SaveChangesAsync(cancellationToken);
}
