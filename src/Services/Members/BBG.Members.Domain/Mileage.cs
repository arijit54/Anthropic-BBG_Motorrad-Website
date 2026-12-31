namespace BBG.Members.Domain;

/// <summary>
/// What a bike's fill-ups say. Fuel use is only known from one full tank to the next: what went in since the last full
/// tank is what the distance used, and part fills on the way count towards it.
/// </summary>
public sealed record Mileage(decimal? AverageKmPerLitre, decimal? LastKmPerLitre, decimal? BestKmPerLitre, decimal? CostPerKm,
    IReadOnlyDictionary<Guid, decimal> KmPerLitre)
{
    public static Mileage Of(IEnumerable<FuelFill> fills)
    {
        var perFill = new Dictionary<Guid, decimal>();
        decimal km = 0, litres = 0, paidKm = 0, paid = 0;
        int? since = null;
        decimal used = 0;
        decimal? spent = 0;
        foreach (var fill in fills.OrderBy(f => f.OdometerKm))
        {
            if (fill.MissedBefore) since = null;
            (used, spent) = (used + fill.Litres, spent + fill.Cost);
            if (!fill.FullTank) continue;
            if (since is { } from)
            {
                var distance = fill.OdometerKm - from;
                perFill[fill.Id] = Round(distance / used);
                (km, litres) = (km + distance, litres + used);
                if (spent is { } cost) (paidKm, paid) = (paidKm + distance, paid + cost);
            }
            (since, used, spent) = (fill.OdometerKm, 0, 0);
        }

        return new Mileage(litres == 0 ? null : Round(km / litres), perFill.Count == 0 ? null : perFill.Values.Last(),
            perFill.Count == 0 ? null : perFill.Values.Max(), paidKm == 0 ? null : Math.Round(paid / paidKm, 2), perFill);
    }

    private static decimal Round(decimal value) => Math.Round(value, 1, MidpointRounding.AwayFromZero);
}
