using BBG.Members.Application.Abstractions;
using BBG.Members.Domain;
using Microsoft.EntityFrameworkCore;

namespace BBG.Members.Infrastructure.Persistence;

internal sealed class MemberReadModel(MembersDbContext db) : IMemberReadModel
{
    public Task<MemberProfileDto?> GetProfileAsync(Guid memberId, CancellationToken cancellationToken) =>
        db.Members.AsNoTracking()
            .Where(m => m.Id == memberId)
            .Select(m => new MemberProfileDto(
                m.Id, m.Email, m.FullName, m.PhoneNumber, m.City, m.JoinedAt,
                m.Motorcycles.OrderByDescending(b => b.Year).ThenBy(b => b.Make)
                    .Select(b => new MotorcycleDto(b.Id, b.Make, b.Model, b.Year, b.RegistrationNumber, b.Nickname, b.Story,
                        b.PhotoId, b.PhotoWidth, b.PhotoHeight)).ToList(),
                m.Handle, m.Bio, m.RidingSince))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<MemberContactDto?> GetContactAsync(Guid memberId, CancellationToken cancellationToken) =>
        db.Members.AsNoTracking()
            .Where(m => m.Id == memberId)
            .Select(m => new MemberContactDto(m.Id, m.FullName, m.Email, m.PhoneNumber))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<Page<MemberContactDto>> ListContactsAsync(int pageNumber, int pageSize, CancellationToken cancellationToken)
    {
        var rows = await db.Members.AsNoTracking()
            .OrderBy(m => m.Id)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize + 1)
            .Select(m => new MemberContactDto(m.Id, m.FullName, m.Email, m.PhoneNumber))
            .ToListAsync(cancellationToken);

        var hasMore = rows.Count > pageSize;
        return new Page<MemberContactDto>(hasMore ? rows[..pageSize] : rows, pageNumber, pageSize, hasMore);
    }

    public async Task<IReadOnlyList<RosterMemberDto>> ListRosterAsync(IReadOnlyCollection<Guid> memberIds, CancellationToken cancellationToken) =>
        await db.Members.AsNoTracking()
            .Where(m => memberIds.Contains(m.Id))
            .Select(m => new RosterMemberDto(m.Id, m.FullName, m.City, m.Handle, m.PhoneNumber))
            .ToListAsync(cancellationToken);

    public async Task<Page<RiderCardDto>> ListPublicRidersAsync(string? search, int pageNumber, int pageSize, CancellationToken cancellationToken)
    {
        var riders = db.Members.AsNoTracking();
        if (search is not null)
        {
            var pattern = $"%{EscapeLike(search)}%";
            riders = riders.Where(m => EF.Functions.ILike(m.FullName, pattern, "\\")
                || EF.Functions.ILike(m.City ?? "", pattern, "\\")
                || EF.Functions.ILike(m.Handle, pattern, "\\"));
        }

        var rows = await riders
            .OrderBy(m => m.FullName).ThenBy(m => m.Id)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize + 1)
            .Select(m => new
            {
                m.Handle, m.FullName, m.City, m.RidingSince, m.Bio, m.JoinedAt,
                BikeCount = m.Motorcycles.Count,
                Lead = m.Motorcycles.OrderByDescending(b => b.PhotoId != null).ThenByDescending(b => b.Year)
                    .Select(b => new { b.Make, b.Model, b.PhotoId }).FirstOrDefault()
            })
            .ToListAsync(cancellationToken);

        var cards = rows.Take(pageSize).Select(r => new RiderCardDto(
            r.Handle, r.FullName, r.City, r.RidingSince, Excerpt(r.Bio), r.BikeCount,
            r.Lead is null ? null : $"{r.Lead.Make} {r.Lead.Model}", r.Lead?.PhotoId, r.JoinedAt)).ToList();
        return new Page<RiderCardDto>(cards, pageNumber, pageSize, rows.Count > pageSize);
    }

    public Task<RiderProfileDto?> GetPublicRiderAsync(string handle, CancellationToken cancellationToken) =>
        db.Members.AsNoTracking()
            .Where(m => m.Handle == handle)
            .Select(m => new RiderProfileDto(
                m.Handle, m.FullName, m.City, m.Bio, m.RidingSince, m.JoinedAt,
                m.Motorcycles.OrderByDescending(b => b.PhotoId != null).ThenByDescending(b => b.Year).ThenBy(b => b.Make)
                    .Select(b => new ShowcaseBikeDto(b.Id, b.Make, b.Model, b.Year, b.Nickname, b.Story, b.PhotoId, b.PhotoWidth, b.PhotoHeight))
                    .ToList()))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<PhotoFileDto?> GetPhotoAsync(Guid photoId, PhotoVariant variant, CancellationToken cancellationToken) =>
        db.MotorcyclePhotos.AsNoTracking()
            .Where(p => p.PhotoId == photoId && p.Variant == variant)
            .Select(p => new PhotoFileDto(p.Data, p.ContentType))
            .SingleOrDefaultAsync(cancellationToken);

    /// <summary>The first lines of a bio for a rider's card; the profile shows it whole.</summary>
    private static string? Excerpt(string? bio)
    {
        if (bio is null) return null;
        var line = bio.Split('\n', 2)[0].Trim();
        return line.Length <= 160 ? line : line[..157].TrimEnd() + "…";
    }

    private static string EscapeLike(string value) => value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
}
