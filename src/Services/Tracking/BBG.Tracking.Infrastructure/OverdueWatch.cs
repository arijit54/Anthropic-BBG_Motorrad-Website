using BBG.BuildingBlocks.Common.Cqrs;
using BBG.Tracking.Application.UseCases;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BBG.Tracking.Infrastructure;

public sealed class OverdueOptions
{
    public const string SectionName = "Overdue";
    /// <summary>A rider silent for this long is reported to the ride leader.</summary>
    public TimeSpan After { get; set; } = TimeSpan.FromMinutes(30);
    public TimeSpan CheckEvery { get; set; } = TimeSpan.FromMinutes(1);
    /// <summary>After a start: when the whole group was out of coverage the service slept, and their phones need a moment to report.</summary>
    public TimeSpan SettleFor { get; set; } = TimeSpan.FromMinutes(3);
}

/// <summary>Looks for silent riders every minute. It runs while the service does, which any one phone sharing its position or watching the live map keeps up.</summary>
internal sealed class OverdueWatch(IServiceScopeFactory scopes, IOptions<OverdueOptions> options, ILogger<OverdueWatch> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var o = options.Value;
        try
        {
            await Task.Delay(o.SettleFor, stoppingToken);
            using var timer = new PeriodicTimer(o.CheckEvery);
            do
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    var found = await scope.ServiceProvider.GetRequiredService<ICommandHandler<FindOverdueRidersCommand, int>>()
                        .HandleAsync(new FindOverdueRidersCommand(o.After), stoppingToken);
                    if (found is { IsSuccess: true, Value: > 0 }) logger.LogWarning("{Count} rider(s) not heard from for {After}; told the leader", found.Value, o.After);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogWarning(ex, "Looking for silent riders failed; trying again in {CheckEvery}", o.CheckEvery);
                }
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) { }
    }
}
