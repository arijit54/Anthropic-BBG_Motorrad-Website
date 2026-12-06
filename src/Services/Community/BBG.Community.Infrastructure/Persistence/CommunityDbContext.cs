using BBG.BuildingBlocks.Common.Cqrs;
using BBG.Community.Domain;
using Microsoft.EntityFrameworkCore;

namespace BBG.Community.Infrastructure.Persistence;

public sealed class CommunityDbContext(DbContextOptions<CommunityDbContext> options) : DbContext(options), IUnitOfWork
{
    public DbSet<Photo> Photos => Set<Photo>();
    public DbSet<PhotoImage> PhotoImages => Set<PhotoImage>();
    public DbSet<Story> Stories => Set<Story>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("community");

        modelBuilder.Entity<Photo>(b =>
        {
            b.ToTable("photos");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Caption).HasMaxLength(Photo.MaxCaptionLength).IsRequired();
            b.Property(x => x.Place).HasMaxLength(Photo.MaxPlaceLength);
            b.Property(x => x.UploaderName).HasMaxLength(80).IsRequired();
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            b.HasIndex(x => new { x.Status, x.PublishedAt });
            b.HasIndex(x => x.UploadedBy);
        });

        // The bytes live in their own table: listing photos never reads them, and deleting a photo deletes them.
        modelBuilder.Entity<PhotoImage>(b =>
        {
            b.ToTable("photo_images");
            b.HasKey(x => new { x.PhotoId, x.Variant });
            b.Property(x => x.Variant).HasConversion<string>().HasMaxLength(10);
            b.Property(x => x.ContentType).HasMaxLength(20).IsRequired();
            b.Property(x => x.Data).IsRequired();
            b.HasOne<Photo>().WithMany().HasForeignKey(x => x.PhotoId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Story>(b =>
        {
            b.ToTable("stories");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.Title).HasMaxLength(Story.MaxTitleLength).IsRequired();
            b.Property(x => x.Summary).HasMaxLength(Story.MaxSummaryLength + 1).IsRequired();
            b.Property(x => x.Body).HasMaxLength(Story.MaxBodyLength).IsRequired();
            b.Property(x => x.AuthorName).HasMaxLength(80).IsRequired();
            b.HasIndex(x => new { x.Kind, x.PublishedAt });
            b.HasIndex(x => x.PublishedAt);
        });
    }

    Task IUnitOfWork.SaveChangesAsync(CancellationToken cancellationToken) => SaveChangesAsync(cancellationToken);
}
