using BBG.BuildingBlocks.Common.Cqrs;
using BBG.Members.Domain;
using Microsoft.EntityFrameworkCore;

namespace BBG.Members.Infrastructure.Persistence;

public sealed class MembersDbContext(DbContextOptions<MembersDbContext> options) : DbContext(options), IUnitOfWork
{
    public DbSet<Member> Members => Set<Member>();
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
            b.Property(x => x.Handle).HasMaxLength(Member.MaxHandleLength);
            b.Property(x => x.Bio).HasMaxLength(Member.MaxBioLength);
            // A handle stays the rider's even while their profile is private, so the index covers every handle.
            b.HasIndex(x => x.Handle).IsUnique().HasFilter("\"Handle\" IS NOT NULL");
            b.HasIndex(x => x.IsPublic).HasFilter("\"IsPublic\"");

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
    }

    Task IUnitOfWork.SaveChangesAsync(CancellationToken cancellationToken) => SaveChangesAsync(cancellationToken);
}
