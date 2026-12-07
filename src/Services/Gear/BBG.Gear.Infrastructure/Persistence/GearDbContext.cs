using BBG.BuildingBlocks.Common.Cqrs;
using BBG.BuildingBlocks.Messaging.Outbox.EntityFrameworkCore;
using BBG.Gear.Domain;
using Microsoft.EntityFrameworkCore;

namespace BBG.Gear.Infrastructure.Persistence;

public sealed class GearDbContext(DbContextOptions<GearDbContext> options) : DbContext(options), IUnitOfWork
{
    public DbSet<GearListing> Listings => Set<GearListing>();
    public DbSet<GearPhoto> Photos => Set<GearPhoto>();
    public DbSet<GearPhotoImage> PhotoImages => Set<GearPhotoImage>();
    public DbSet<GearInterest> Interests => Set<GearInterest>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("gear");
        modelBuilder.AddOutboxMessages();

        modelBuilder.Entity<GearListing>(b =>
        {
            b.ToTable("listings");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.OwnerName).HasMaxLength(80).IsRequired();
            b.Property(x => x.Title).HasMaxLength(GearListing.MaxTitleLength).IsRequired();
            b.Property(x => x.Description).HasMaxLength(GearListing.MaxDescriptionLength);
            b.Property(x => x.Category).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.Condition).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.Size).HasMaxLength(GearListing.MaxSizeLength);
            b.Property(x => x.City).HasMaxLength(GearListing.MaxCityLength);
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.RejectionReason).HasMaxLength(GearListing.MaxReasonLength);
            b.Ignore(x => x.IsPublic);
            b.HasMany(x => x.Photos).WithOne().HasForeignKey(p => p.ListingId).OnDelete(DeleteBehavior.Cascade);
            b.Navigation(x => x.Photos).UsePropertyAccessMode(PropertyAccessMode.Field).HasField("_photos");
            b.HasIndex(x => new { x.Status, x.ApprovedAt });
            b.HasIndex(x => x.OwnerId);
        });

        modelBuilder.Entity<GearPhoto>(b =>
        {
            b.ToTable("photos");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
        });

        // The bytes live in their own table: listing gear never reads them, and removing a photo removes them.
        modelBuilder.Entity<GearPhotoImage>(b =>
        {
            b.ToTable("photo_images");
            b.HasKey(x => new { x.PhotoId, x.Variant });
            b.Property(x => x.Variant).HasConversion<string>().HasMaxLength(10);
            b.Property(x => x.ContentType).HasMaxLength(20).IsRequired();
            b.Property(x => x.Data).IsRequired();
            b.HasOne<GearPhoto>().WithMany().HasForeignKey(x => x.PhotoId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<GearInterest>(b =>
        {
            b.ToTable("interests");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.MemberName).HasMaxLength(80).IsRequired();
            b.Property(x => x.PhoneNumber).HasMaxLength(40).IsRequired();
            b.Property(x => x.Message).HasMaxLength(GearInterest.MaxMessageLength);
            b.HasIndex(x => new { x.ListingId, x.MemberId }).IsUnique();
            b.HasIndex(x => x.MemberId);
            b.HasOne<GearListing>().WithMany().HasForeignKey(x => x.ListingId).OnDelete(DeleteBehavior.Cascade);
        });
    }

    Task IUnitOfWork.SaveChangesAsync(CancellationToken cancellationToken) => SaveChangesAsync(cancellationToken);
}
