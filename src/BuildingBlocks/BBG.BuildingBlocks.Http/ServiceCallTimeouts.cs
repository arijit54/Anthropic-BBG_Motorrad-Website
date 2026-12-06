using Microsoft.Extensions.Configuration;

namespace BBG.BuildingBlocks.Http;

/// <summary>
/// How long one service waits for another. Defaults fail fast (2 s per attempt, 5 s in all). On hosts that
/// stop idle services, set ServiceCalls:AttemptTimeoutSeconds / TotalTimeoutSeconds to cover a cold start.
/// </summary>
public sealed record ServiceCallTimeouts(TimeSpan Attempt, TimeSpan Total, bool Configured)
{
    public const string SectionName = "ServiceCalls";

    public static ServiceCallTimeouts From(IConfiguration configuration)
    {
        var section = configuration.GetSection(SectionName);
        var attempt = section.GetValue<double?>("AttemptTimeoutSeconds");
        var total = section.GetValue<double?>("TotalTimeoutSeconds");
        var a = TimeSpan.FromSeconds(attempt ?? 2);
        var t = TimeSpan.FromSeconds(total ?? 5);
        if (t < a) t = a;   // the total budget can never be shorter than one attempt
        return new ServiceCallTimeouts(a, t, attempt is not null || total is not null);
    }
}
