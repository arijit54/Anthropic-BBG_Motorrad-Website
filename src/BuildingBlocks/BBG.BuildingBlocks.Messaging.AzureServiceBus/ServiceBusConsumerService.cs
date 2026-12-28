using Azure;
using Azure.Messaging.ServiceBus;
using Azure.Messaging.ServiceBus.Administration;
using BBG.BuildingBlocks.Messaging.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BBG.BuildingBlocks.Messaging.AzureServiceBus;

/// <summary>
/// Receives this service's subscription on the events topic and dispatches each message to its handler.
/// At start it makes sure the topic and subscription exist and that the subscription's rules match exactly the
/// events this service handles (the counterpart of the RabbitMQ queue bindings).
/// </summary>
internal sealed class ServiceBusConsumerService(
    ServiceBusConnection connection,
    EventSubscriptionRegistry registry,
    IServiceScopeFactory scopeFactory,
    IOptions<ServiceBusOptions> options,
    ILogger<ServiceBusConsumerService> logger) : BackgroundService
{
    private const int MaxDeliveryCount = 10;   // the broker's own redelivery limit (lost locks, crashes) before dead-lettering
    private ServiceBusProcessor? _processor;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var o = options.Value;
        if (string.IsNullOrWhiteSpace(o.SubscriptionName))
        {
            throw new InvalidOperationException("ServiceBus:SubscriptionName must be configured for a service that consumes events.");
        }

        if (o.ManageRules) await PrepareSubscriptionWithRetryAsync(o, stoppingToken);
        if (stoppingToken.IsCancellationRequested) return;

        _processor = connection.Client.CreateProcessor(o.TopicName, o.SubscriptionName, new ServiceBusProcessorOptions
        {
            AutoCompleteMessages = false,
            MaxConcurrentCalls = 1,
            PrefetchCount = o.PrefetchCount,
            MaxAutoLockRenewalDuration = TimeSpan.FromMinutes(5),
        });
        _processor.ProcessMessageAsync += OnMessageAsync;
        _processor.ProcessErrorAsync += OnErrorAsync;
        await _processor.StartProcessingAsync(stoppingToken);

        logger.LogInformation("Receiving {Topic}/{Subscription} for events: {Events}", o.TopicName, o.SubscriptionName, string.Join(", ", registry.EventNames));
        await Task.Delay(Timeout.Infinite, stoppingToken).ContinueWith(_ => { }, CancellationToken.None);
        await _processor.StopProcessingAsync(CancellationToken.None);
    }

    private async Task OnMessageAsync(ProcessMessageEventArgs args)
    {
        var message = args.Message;
        var eventName = message.Subject ?? string.Empty;
        var result = await EventDelivery.DeliverAsync(registry, scopeFactory, eventName, message.Body.ToString(),
            options.Value.MaxDeliveryAttempts, logger, args.CancellationToken);

        switch (result.Outcome)
        {
            case DeliveryOutcome.Handled:
                await args.CompleteMessageAsync(message, args.CancellationToken);
                break;
            case DeliveryOutcome.NoHandler:
                // Only reaches here before the rules are in place (a new subscription receives everything).
                logger.LogDebug("No handler for {Event}; skipping message {MessageId}", eventName, message.MessageId);
                await args.CompleteMessageAsync(message, args.CancellationToken);
                break;
            default:
                logger.LogError(result.Error, "Handling {Event} failed permanently; dead-lettering message {MessageId}", eventName, message.MessageId);
                var description = result.Error?.Message ?? "Handler failed";
                await args.DeadLetterMessageAsync(message, "HandlerFailed",
                    description.Length <= 1024 ? description : description[..1024], args.CancellationToken);
                break;
        }
    }

    private Task OnErrorAsync(ProcessErrorEventArgs args)
    {
        logger.LogWarning(args.Exception, "Service Bus {Source} error on {Entity}", args.ErrorSource, args.EntityPath);
        return Task.CompletedTask;
    }

    private async Task PrepareSubscriptionWithRetryAsync(ServiceBusOptions o, CancellationToken stoppingToken)
    {
        var delay = TimeSpan.FromSeconds(1);
        for (var attempt = 1; attempt <= 6 && !stoppingToken.IsCancellationRequested; attempt++)
        {
            try
            {
                await PrepareSubscriptionAsync(connection.CreateAdministrationClient(), o, stoppingToken);
                return;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Could not prepare subscription {Topic}/{Subscription} (attempt {Attempt}); retrying in {Delay}",
                    o.TopicName, o.SubscriptionName, attempt, delay);
                await Task.Delay(delay, stoppingToken).ContinueWith(_ => { }, CancellationToken.None);
                delay = TimeSpan.FromSeconds(Math.Min(delay.TotalSeconds * 2, 30));
            }
        }

        logger.LogError("Receiving {Topic}/{Subscription} with its current rules; they could not be updated", o.TopicName, o.SubscriptionName);
    }

    private async Task PrepareSubscriptionAsync(ServiceBusAdministrationClient admin, ServiceBusOptions o, CancellationToken ct)
    {
        if (!await admin.TopicExistsAsync(o.TopicName, ct))
        {
            await IgnoreConflict(() => admin.CreateTopicAsync(new CreateTopicOptions(o.TopicName) { RequiresDuplicateDetection = true }, ct));
        }

        if (!await admin.SubscriptionExistsAsync(o.TopicName, o.SubscriptionName, ct))
        {
            await IgnoreConflict(() => admin.CreateSubscriptionAsync(
                new CreateSubscriptionOptions(o.TopicName, o.SubscriptionName) { MaxDeliveryCount = MaxDeliveryCount }, ct));
        }

        var existing = new List<ExistingRule>();
        await foreach (var rule in admin.GetRulesAsync(o.TopicName, o.SubscriptionName, ct))
        {
            existing.Add(new ExistingRule(rule.Name, (rule.Filter as CorrelationRuleFilter)?.Subject));
        }

        var plan = SubscriptionRules.Plan(existing, registry.EventNames);
        var creating = plan.ToCreate.Select(c => c.Rule).ToHashSet(StringComparer.Ordinal);

        // A rule with the right name but the wrong filter goes first; the rest only after the new rules exist,
        // so no event is missed while the rules change.
        foreach (var name in plan.ToDelete.Where(creating.Contains)) await admin.DeleteRuleAsync(o.TopicName, o.SubscriptionName, name, ct);
        foreach (var (rule, eventName) in plan.ToCreate)
        {
            await IgnoreConflict(() => admin.CreateRuleAsync(o.TopicName, o.SubscriptionName,
                new CreateRuleOptions(rule, new CorrelationRuleFilter { Subject = eventName }), ct));
        }
        foreach (var name in plan.ToDelete.Where(n => !creating.Contains(n))) await admin.DeleteRuleAsync(o.TopicName, o.SubscriptionName, name, ct);

        if (plan.ToCreate.Count > 0 || plan.ToDelete.Count > 0)
        {
            logger.LogInformation("Subscription {Subscription} rules: added {Added}, removed {Removed}",
                o.SubscriptionName, plan.ToCreate.Count, plan.ToDelete.Count);
        }
    }

    // Another replica may create the same entity at the same moment.
    private static async Task IgnoreConflict(Func<Task> create)
    {
        try { await create(); }
        catch (ServiceBusException ex) when (ex.Reason == ServiceBusFailureReason.MessagingEntityAlreadyExists) { }
        catch (RequestFailedException ex) when (ex.Status == 409) { }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        if (_processor is not null) await _processor.DisposeAsync();
    }
}
