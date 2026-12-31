using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using BBG.Notifications.Application.Abstractions;

namespace BBG.Notifications.Infrastructure.Clients;

/// <summary>
/// REST adapter for the Members service. Transport failures propagate, so the message consumer
/// retries and eventually dead-letters instead of silently dropping a notification.
/// </summary>
internal sealed class MembersRestClient(HttpClient http) : IMemberContactDirectory
{
    private const int PageSize = 200;

    private sealed record ContactResponse(Guid Id, string FullName, string Email, string PhoneNumber);
    private sealed record PageResponse(List<ContactResponse> Items, int PageNumber, int PageSize, bool HasMore);

    public async Task<RecipientContact?> FindAsync(Guid memberId, CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync($"internal/members/{memberId}/contact", cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();

        var c = await response.Content.ReadFromJsonAsync<ContactResponse>(cancellationToken);
        return c is null ? null : new RecipientContact(c.Id, c.FullName, c.Email);
    }

    public async IAsyncEnumerable<RecipientContact> GetAllAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        for (var page = 1; ; page++)
        {
            var result = await http.GetFromJsonAsync<PageResponse>($"internal/members/contacts?page={page}&pageSize={PageSize}", cancellationToken)
                         ?? throw new HttpRequestException("Empty response from Members service.");

            foreach (var c in result.Items)
            {
                yield return new RecipientContact(c.Id, c.FullName, c.Email);
            }

            if (!result.HasMore) yield break;
        }
    }
}

/// <summary>Reads the due reminders of every rider's garage from the Members service.</summary>
internal sealed class BikeRemindersRestClient(HttpClient http) : IBikeReminderSource
{
    public async Task<IReadOnlyList<DueBikeReminder>> ListDueAsync(CancellationToken cancellationToken) =>
        await http.GetFromJsonAsync<List<DueBikeReminder>>("internal/members/due-reminders", cancellationToken) ?? [];
}
