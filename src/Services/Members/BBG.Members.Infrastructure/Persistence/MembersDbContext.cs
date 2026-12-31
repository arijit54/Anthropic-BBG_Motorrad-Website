using BBG.BuildingBlocks.Common.Cqrs;
using BBG.Members.Domain;
using Microsoft.EntityFrameworkCore;

namespace BBG.Members.Infrastructure.Persistence;

public sealed class MembersDbContext(DbContextOptions<MembersDbContext> options) : DbContext(options), IUnitOfWork
{
    public DbSet<Member> Members => Set<Member>();
    public DbSet<BikeLog> BikeLogs => Set<BikeLog>();
    public DbSet<RideLog> RideLogs => Set<RideLog>();
    public DbSet<MotorcyclePhoto> MotorcyclePhotos => Set<MotorcyclePhoto>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("members");
        modelBuilder.Entity<Member>(b =>
        {
            b.ToTable("members");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Email).HasMaxLength(254).IsRequired();
            b.Property(x => x.FullName).HasMaxLength(120).IsRequired();
            b.Property(x => x.PhoneNumber).HasMaxLength(20).IsRequired();
            b.Property(x => x.City).HasMaxLength(80);
            b.HasIndex(x => x.FullName);
            b.Property(x => x.Handle).HasMaxLength(Member.MaxHandleLength).IsRequired();
            b.Property(x => x.Bio).HasMaxLength(Member.MaxBioLength);
            b.HasIndex(x => x.Handle).IsUnique();

            b.OwnsMany(x => x.Motorcycles, m =>
            {
                m.ToTable("motorcycles");
                m.WithOwner().HasForeignKey("MemberId");
                m.HasKey(x => x.Id);
                m.Property(x => x.Id).ValueGeneratedNever();
                m.Property(x => x.Make).HasMaxLength(60).IsRequired();
                m.Property(x => x.Model).HasMaxLength(60).IsRequired();
                m.Property(x => x.RegistrationNumber).HasMaxLength(20);
                m.Property(x => x.Nickname).HasMaxLength(Motorcycle.MaxNicknameLength);
                m.Property(x => x.Story).HasMaxLength(Motorcycle.MaxStoryLength);
            });
            b.Navigation(x => x.Motorcycles).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        modelBuilder.Entity<MotorcyclePhoto>(b =>
        {
            b.ToTable("motorcycle_photos");
            b.HasKey(x => new { x.PhotoId, x.Variant });
            b.Property(x => x.Variant).HasConversion<string>().HasMaxLength(10);
            b.Property(x => x.ContentType).HasMaxLength(20).IsRequired();
            b.Property(x => x.Data).IsRequired();
            b.HasIndex(x => x.MemberId);
        });

        modelBuilder.Entity<RideLog>(b =>
        {
            b.ToTable("ride_logs");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Name).HasMaxLength(RideLog.MaxNameLength).IsRequired();
            b.Property(x => x.Km).HasPrecision(6, 1);
            b.HasIndex(x => new { x.MemberId, x.StartedAt });
            b.HasIndex(x => x.RodeOn);
        });

        modelBuilder.Entity<BikeLog>(b =>
        {
            b.ToTable("bike_logs");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.HasIndex(x => x.MemberId);
            b.OwnsMany(x => x.Fills, f =>
            {
                f.ToTable("bike_fills");
                f.WithOwner().HasForeignKey("MotorcycleId");
                f.HasKey(x => x.Id);
                f.Property(x => x.Id).ValueGeneratedNever();
                f.Property(x => x.Litres).HasPrecision(6, 2);
                f.Property(x => x.Cost).HasPrecision(9, 2);
            });
            b.OwnsMany(x => x.Reminders, r =>
            {
                r.ToTable("bike_reminders");
                r.WithOwner().HasForeignKey("MotorcycleId");
                r.HasKey(x => x.Id);
                r.Property(x => x.Id).ValueGeneratedNever();
                r.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
                r.Property(x => x.Label).HasMaxLength(BikeReminder.MaxLabelLength);
            });
            b.Navigation(x => x.Fills).UsePropertyAccessMode(PropertyAccessMode.Field);
            b.Navigation(x => x.Reminders).UsePropertyAccessMode(PropertyAccessMode.Field);
        });
    }

    Task IUnitOfWork.SaveChangesAsync(CancellationToken cancellationToken) => SaveChangesAsync(cancellationToken);
}
