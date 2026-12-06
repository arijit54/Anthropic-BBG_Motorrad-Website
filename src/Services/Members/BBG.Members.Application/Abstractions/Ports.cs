using BBG.Members.Domain;

namespace BBG.Members.Application.Abstractions;

/// <summary>Write-side persistence for the Member aggregate.</summary>
public interface IMemberRepository
{
    Task<Member?> GetAsync(Guid memberId, CancellationToken cancellationToken);
    Task<bool> ExistsAsync(Guid memberId, CancellationToken cancellationToken);
    void Add(Member member);
}

public sealed record MotorcycleDto(Guid Id, string Make, string Model, int Year, string? RegistrationNumber);

public sealed record MemberProfileDto(
    Guid Id, string Email, string FullName, string PhoneNumber, string? City, DateTimeOffset JoinedAt, IReadOnlyList<MotorcycleDto> Motorcycles);

/// <summary>Minimal data other services may read over REST (to notify a rider, or check they exist).</summary>
public sealed record MemberContactDto(Guid Id, string FullName, string Email, string PhoneNumber);

public sealed record Page<T>(IReadOnlyList<T> Items, int PageNumber, int PageSize, bool HasMore);

/// <summary>Read-side queries (projections, no tracking). Segregated from the repository on purpose.</summary>
public interface IMemberReadModel
{
    Task<MemberProfileDto?> GetProfileAsync(Guid memberId, CancellationToken cancellationToken);
    Task<MemberContactDto?> GetContactAsync(Guid memberId, CancellationToken cancellationToken);
    Task<Page<MemberContactDto>> ListContactsAsync(int pageNumber, int pageSize, CancellationToken cancellationToken);
}
