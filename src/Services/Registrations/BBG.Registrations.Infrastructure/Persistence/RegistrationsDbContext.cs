using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Messaging.Outbox.EntityFrameworkCore;
using BBG.Registrations.Domain;
using Microsoft.EntityFrameworkCore;

namespace BBG.Registrations.Infrastructure.Persistence;

public sealed class RegistrationsDbContext(DbContextOptions<RegistrationsDbContext> options) : DbContext(options), IUnitOfWork
{
    public DbSet<RideRegistration> Registrations => Set<RideRegistration>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("registrations");
        modelBuilder.AddOutboxMessages();

        modelBuilder.Entity<RideRegistration>(b =>
        {
            b.ToTable("ride_registrations");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.RideTitle).HasMaxLength(120).IsRequired();
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.StatusReason).HasMaxLength(500);
            b.Ignore(x => x.IsActive);
            b.Property<uint>("Version").IsRowVersion();

            b.HasIndex(x => x.MemberId);
            // Safety net behind the application check: one active registration per member per ride.
            b.HasIndex(x => new { x.RideId, x.MemberId })
                .IsUnique()
                .HasFilter("\"Status\" IN ('Pending', 'Waitlisted', 'Confirmed')");
        });
    }

    Task IUnitOfWork.SaveChangesAsync(CancellationToken cancellationToken) => SaveChangesAsync(cancellationToken);
}
