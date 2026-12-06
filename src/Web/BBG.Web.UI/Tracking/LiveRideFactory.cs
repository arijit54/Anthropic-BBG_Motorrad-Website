using Microsoft.Extensions.DependencyInjection;

namespace BBG.Web.UI.Tracking;

/// <summary>
/// Creates the live page's per-visit objects. They are made with ActivatorUtilities rather than
/// registered as transients, so the container does not hold on to them: the page disposes them.
/// </summary>
public sealed class LiveRideFactory(IServiceProvider services)
{
    public LiveRideConnection CreateConnection() => ActivatorUtilities.CreateInstance<LiveRideConnection>(services);

    public PositionSharer CreateSharer() => ActivatorUtilities.CreateInstance<PositionSharer>(services);
}
