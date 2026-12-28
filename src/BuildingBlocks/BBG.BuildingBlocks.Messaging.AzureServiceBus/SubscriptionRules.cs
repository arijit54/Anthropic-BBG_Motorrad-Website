namespace BBG.BuildingBlocks.Messaging.AzureServiceBus;

/// <summary>An existing filter rule on a subscription: its name and, for a correlation filter, the subject it matches.</summary>
internal sealed record ExistingRule(string Name, string? Subject);

/// <summary>The changes that make a subscription receive exactly the events this service handles.</summary>
internal sealed record RulePlan(IReadOnlyList<(string Rule, string EventName)> ToCreate, IReadOnlyList<string> ToDelete);

/// <summary>
/// One correlation rule per handled event (subject = event name), named after the event. Other rules, such as
/// the catch-all <c>$Default</c> a new subscription starts with, are removed once the event rules exist.
/// </summary>
internal static class SubscriptionRules
{
    public const int MaxRuleNameLength = 50;

    public static string RuleName(string eventName) =>
        eventName.Length <= MaxRuleNameLength ? eventName : eventName[..MaxRuleNameLength];

    public static RulePlan Plan(IEnumerable<ExistingRule> existing, IEnumerable<string> eventNames)
    {
        var wanted = eventNames.Distinct(StringComparer.Ordinal).ToDictionary(RuleName, e => e, StringComparer.Ordinal);
        var current = existing.ToList();

        var correct = current.Where(r => wanted.TryGetValue(r.Name, out var e) && string.Equals(r.Subject, e, StringComparison.Ordinal))
            .Select(r => r.Name).ToHashSet(StringComparer.Ordinal);
        var toCreate = wanted.Where(w => !correct.Contains(w.Key)).Select(w => (w.Key, w.Value)).ToList();
        var toDelete = current.Where(r => !correct.Contains(r.Name)).Select(r => r.Name).ToList();
        return new RulePlan(toCreate, toDelete);
    }
}
