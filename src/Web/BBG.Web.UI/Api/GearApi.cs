using System.Globalization;
using System.Net.Http.Json;
using Microsoft.JSInterop;

namespace BBG.Web.UI.Api;

public sealed record GearPhotoInfo(Guid Id, int Width, int Height);

public sealed record GearSummary(
    Guid Id, string Title, string Category, string Condition, string? Size, string? City,
    int? RentPerDay, int? Deposit, int? SalePrice, Guid? CoverPhotoId, string OwnerName,
    string Status, string? RejectionReason, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, int InterestCount);

public sealed record GearMyInterest(string? Message, DateTimeOffset At);

public sealed record GearListing(
    Guid Id, string Title, string? Description, string Category, string Condition, string? Size, string? City,
    int? RentPerDay, int? Deposit, int? SalePrice, List<GearPhotoInfo> Photos,
    string OwnerName, string Status, string? RejectionReason, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt,
    int InterestCount, bool IsMine, bool CanManage, GearMyInterest? MyInterest);

public sealed record GearInterest(Guid Id, string MemberName, string PhoneNumber, string? Message, DateTimeOffset CreatedAt);

/// <summary>The listing form. Rent and sale are switched on separately; prices are whole rupees.</summary>
public sealed class GearForm
{
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string Category { get; set; } = "Jacket";
    public string Condition { get; set; } = "Good";
    public string? Size { get; set; }
    public string? City { get; set; }
    public bool ForRent { get; set; } = true;
    public bool ForSale { get; set; }
    public int? RentPerDay { get; set; }
    public int? Deposit { get; set; }
    public int? SalePrice { get; set; }

    public static GearForm From(GearListing l) => new()
    {
        Title = l.Title, Description = l.Description, Category = l.Category, Condition = l.Condition, Size = l.Size, City = l.City,
        ForRent = l.RentPerDay is not null, ForSale = l.SalePrice is not null,
        RentPerDay = l.RentPerDay, Deposit = l.Deposit, SalePrice = l.SalePrice
    };

    /// <summary>The request body: prices that are switched off are sent as null.</summary>
    public object ToRequest() => new
    {
        Title, Description, Category, Condition, Size, City,
        RentPerDay = ForRent ? RentPerDay : null,
        Deposit = ForRent ? Deposit : null,
        SalePrice = ForSale ? SalePrice : null
    };
}

/// <summary>Names and wording for gear, shared by the pages.</summary>
public static class GearText
{
    public static readonly (string Key, string Label)[] Categories =
    [
        ("Helmet", "Helmets"), ("Jacket", "Jackets"), ("Pants", "Riding pants"), ("Gloves", "Gloves"), ("Boots", "Boots"),
        ("RainGear", "Rain gear"), ("Protection", "Armour & protection"), ("Luggage", "Luggage"), ("Electronics", "Intercoms & cameras"),
        ("Other", "Other")
    ];

    public static readonly (string Key, string Label)[] Conditions = [("New", "New, unused"), ("LikeNew", "Like new"), ("Good", "Good"), ("Fair", "Fair, well used")];

    public static string Category(string key) => key switch
    {
        "Helmet" => "Helmet", "Jacket" => "Jacket", "Pants" => "Riding pants", "Gloves" => "Gloves", "Boots" => "Boots",
        "RainGear" => "Rain gear", "Protection" => "Protection", "Luggage" => "Luggage", "Electronics" => "Electronics", _ => "Other"
    };

    public static string Condition(string key) => key switch
    {
        "New" => "New", "LikeNew" => "Like new", "Good" => "Good", "Fair" => "Fair", _ => key
    };

    /// <summary>Indian grouping (₹1,50,000), done by hand: the browser build may not carry the en-IN culture.</summary>
    public static string Rupees(int amount)
    {
        var digits = Math.Abs(amount).ToString(CultureInfo.InvariantCulture);
        if (digits.Length > 3)
        {
            var head = digits[..^3];
            var groups = new List<string>();
            for (var end = head.Length; end > 0; end -= 2) groups.Insert(0, head[Math.Max(0, end - 2)..end]);
            digits = string.Join(',', groups) + "," + digits[^3..];
        }
        return (amount < 0 ? "-₹" : "₹") + digits;
    }

    /// <summary>"₹300/day", "₹4,500", or "₹300/day · ₹4,500 to buy".</summary>
    public static string Price(int? rentPerDay, int? salePrice) => (rentPerDay, salePrice) switch
    {
        ({ } r, { } s) => $"{Rupees(r)}/day · {Rupees(s)} to buy",
        ({ } r, null) => $"{Rupees(r)}/day",
        (null, { } s) => Rupees(s),
        _ => ""
    };

    public static string Offer(int? rentPerDay, int? salePrice) => (rentPerDay, salePrice) switch
    {
        (not null, not null) => "Rent or buy",
        (not null, null) => "For rent",
        _ => "For sale"
    };

    /// <summary>The number for a tel: link: digits and a leading +.</summary>
    public static string TelNumber(string phone) => new(phone.Where((c, i) => char.IsAsciiDigit(c) || (c == '+' && i == phone.IndexOf('+'))).ToArray());

    /// <summary>
    /// A WhatsApp chat with the rider, starting with a line about the item. Ten-digit numbers are taken as Indian
    /// mobiles (91 in front); a number with a country code is used as written.
    /// </summary>
    public static string WhatsAppLink(string phone, string title)
    {
        var digits = new string(phone.Where(char.IsAsciiDigit).ToArray());
        if (digits.StartsWith('0')) digits = digits.TrimStart('0');
        if (digits.Length == 10) digits = "91" + digits;
        var text = Uri.EscapeDataString($"Hi! About your interest in my \"{title}\" on the BBG MOTORRAD gear exchange:");
        return $"https://wa.me/{digits}?text={text}";
    }

    public static (string Label, string Css) Status(string status) => status switch
    {
        "PendingReview" => ("Waiting for a captain", "warn"),
        "Approved" => ("Live", "ok"),
        "Rejected" => ("Needs changes", "bad"),
        "Closed" => ("Closed", ""),
        _ => (status, "")
    };
}

public interface IGearApi
{
    Task<ApiResult<List<GearSummary>>> BrowseAsync(string? category, string? offer, string? search, CancellationToken ct = default);
    Task<ApiResult<GearListing>> GetAsync(Guid id, CancellationToken ct = default);
    Task<ApiResult<List<GearSummary>>> ListMineAsync(CancellationToken ct = default);
    Task<ApiResult<List<GearSummary>>> ListInterestedAsync(CancellationToken ct = default);
    Task<ApiResult<List<GearSummary>>> ListPendingAsync(CancellationToken ct = default);
    Task<ApiResult<Guid>> CreateAsync(GearForm form, CancellationToken ct = default);
    Task<ApiResult> EditAsync(Guid id, GearForm form, CancellationToken ct = default);
    Task<ApiResult> CloseAsync(Guid id, CancellationToken ct = default);
    Task<ApiResult<GearPhotoInfo>> AddPhotoAsync(Guid id, PreparedPhoto photo, CancellationToken ct = default);
    Task<ApiResult> RemovePhotoAsync(Guid id, Guid photoId, CancellationToken ct = default);
    Task<ApiResult<List<GearInterest>>> ListInterestsAsync(Guid id, CancellationToken ct = default);
    Task<ApiResult> ShowInterestAsync(Guid id, string? message, CancellationToken ct = default);
    Task<ApiResult> WithdrawInterestAsync(Guid id, CancellationToken ct = default);
    Task<ApiResult> ApproveAsync(Guid id, CancellationToken ct = default);
    Task<ApiResult> RejectAsync(Guid id, string reason, CancellationToken ct = default);
}

internal sealed class GearApi(HttpClient http, IJSRuntime js) : IGearApi
{
    private const string Base = "api/gear/listings";
    private sealed record Created(Guid Id);

    public async Task<ApiResult<List<GearSummary>>> BrowseAsync(string? category, string? offer, string? search, CancellationToken ct = default)
    {
        var query = new List<string>();
        if (!string.IsNullOrEmpty(category)) query.Add("category=" + Uri.EscapeDataString(category));
        if (!string.IsNullOrEmpty(offer)) query.Add("offer=" + Uri.EscapeDataString(offer));
        if (!string.IsNullOrWhiteSpace(search)) query.Add("search=" + Uri.EscapeDataString(search.Trim()));
        return await ApiResponseReader.ReadAsync<List<GearSummary>>(await http.GetAsync(Base + (query.Count > 0 ? "?" + string.Join('&', query) : ""), ct), ct);
    }

    public async Task<ApiResult<GearListing>> GetAsync(Guid id, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync<GearListing>(await http.GetAsync($"{Base}/{id}", ct), ct);

    public async Task<ApiResult<List<GearSummary>>> ListMineAsync(CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync<List<GearSummary>>(await http.GetAsync($"{Base}/mine", ct), ct);

    public async Task<ApiResult<List<GearSummary>>> ListInterestedAsync(CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync<List<GearSummary>>(await http.GetAsync($"{Base}/interested", ct), ct);

    public async Task<ApiResult<List<GearSummary>>> ListPendingAsync(CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync<List<GearSummary>>(await http.GetAsync($"{Base}/pending", ct), ct);

    public async Task<ApiResult<Guid>> CreateAsync(GearForm form, CancellationToken ct = default)
    {
        var result = await ApiResponseReader.ReadAsync<Created>(await http.PostAsJsonAsync(Base, form.ToRequest(), ct), ct);
        return new ApiResult<Guid>(result.Value?.Id ?? Guid.Empty, result.Error, result.Status);
    }

    public async Task<ApiResult> EditAsync(Guid id, GearForm form, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync(await http.PutAsJsonAsync($"{Base}/{id}", form.ToRequest(), ct), ct);

    public async Task<ApiResult> CloseAsync(Guid id, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync(await http.PostAsync($"{Base}/{id}/close", null, ct), ct);

    public async Task<ApiResult<GearPhotoInfo>> AddPhotoAsync(Guid id, PreparedPhoto photo, CancellationToken ct = default)
    {
        await using var module = await js.InvokeAsync<IJSObjectReference>("import", ct, PreparedPhotoUpload.Module);
        using var form = await PreparedPhotoUpload.BuildAsync(module, photo, ct);
        var result = await ApiResponseReader.ReadAsync<GearPhotoInfo>(await http.PostAsync($"{Base}/{id}/photos", form, ct), ct);
        if (result.IsSuccess) await module.InvokeVoidAsync("discard", ct, photo.Key);
        return result;
    }

    public async Task<ApiResult> RemovePhotoAsync(Guid id, Guid photoId, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync(await http.DeleteAsync($"{Base}/{id}/photos/{photoId}", ct), ct);

    public async Task<ApiResult<List<GearInterest>>> ListInterestsAsync(Guid id, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync<List<GearInterest>>(await http.GetAsync($"{Base}/{id}/interests", ct), ct);

    public async Task<ApiResult> ShowInterestAsync(Guid id, string? message, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync(await http.PutAsJsonAsync($"{Base}/{id}/interest", new { message }, ct), ct);

    public async Task<ApiResult> WithdrawInterestAsync(Guid id, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync(await http.DeleteAsync($"{Base}/{id}/interest", ct), ct);

    public async Task<ApiResult> ApproveAsync(Guid id, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync(await http.PostAsync($"{Base}/{id}/approve", null, ct), ct);

    public async Task<ApiResult> RejectAsync(Guid id, string reason, CancellationToken ct = default) =>
        await ApiResponseReader.ReadAsync(await http.PostAsJsonAsync($"{Base}/{id}/reject", new { reason }, ct), ct);
}
