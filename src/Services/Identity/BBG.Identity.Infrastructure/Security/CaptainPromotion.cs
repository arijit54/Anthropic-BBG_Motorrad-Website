using BBG.BuildingBlocks.Common.Cqrs;
using BBG.Identity.Application.UseCases;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace BBG.Identity.Infrastructure.Security;

/// <summary>
/// Applies the captain list to existing accounts each time the service starts (a changed setting restarts it),
/// in the background so that starting isn't slower.
/// </summary>
internal sealed class CaptainPromotion(IServiceScopeFactory scopes, ILogger<CaptainPromotion> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var result = await scope.ServiceProvider.GetRequiredService<ICommandHandler<PromoteCaptainsCommand, int>>()
                .HandleAsync(new PromoteCaptainsCommand(), stoppingToken);
            if (result.IsSuccess && result.Value > 0) logger.LogInformation("Made {Count} listed rider(s) captains", result.Value);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Could not apply the captain list; the next start tries again");
        }
    }
}
