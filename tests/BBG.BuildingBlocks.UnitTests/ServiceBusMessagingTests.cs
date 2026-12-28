using BBG.BuildingBlocks.Messaging.Abstractions;
using BBG.BuildingBlocks.Messaging.AzureServiceBus;
using BBG.BuildingBlocks.Messaging.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace BBG.BuildingBlocks.UnitTests;

public sealed class ServiceBusMessagingTests
{
    public sealed record SomethingHappened(string What) : IntegrationEvent;

    private sealed class Recorder
    {
        public List<string> Seen { get; } = [];
        public int FailuresLeft { get; set; }
    }

    private sealed class SomethingHandler(Recorder recorder) : IIntegrationEventHandler<SomethingHappened>
    {
        public Task HandleAsync(SomethingHappened e, CancellationToken ct)
        {
            if (recorder.FailuresLeft-- > 0) throw new InvalidOperationException("boom");
            recorder.Seen.Add(e.What);
            return Task.CompletedTask;
        }
    }

    private static (EventSubscriptionRegistry Registry, IServiceScopeFactory Scopes, Recorder Recorder) Subscribed(int failures = 0)
    {
        var services = new ServiceCollection();
        var recorder = new Recorder { FailuresLeft = failures };
        services.AddSingleton(recorder);
        new MessagingBuilder(services, _ => { }).Subscribe<SomethingHappened, SomethingHandler>();
        var provider = services.BuildServiceProvider();
        return (provider.GetRequiredService<EventSubscriptionRegistry>(), provider.GetRequiredService<IServiceScopeFactory>(), recorder);
    }

    private static Task<DeliveryResult> Deliver(EventSubscriptionRegistry registry, IServiceScopeFactory scopes, string eventName, int maxAttempts = 3) =>
        EventDelivery.DeliverAsync(registry, scopes, eventName, IntegrationEventSerializer.Serialize(new SomethingHappened("ride")),
            maxAttempts, NullLogger.Instance, CancellationToken.None, _ => TimeSpan.Zero);

    [Fact]
    public async Task A_message_reaches_its_handler()
    {
        var (registry, scopes, recorder) = Subscribed();
        var result = await Deliver(registry, scopes, nameof(SomethingHappened));
        Assert.Equal(DeliveryOutcome.Handled, result.Outcome);
        Assert.Equal(["ride"], recorder.Seen);
    }

    [Fact]
    public async Task A_failing_handler_is_retried_then_reported_for_dead_lettering()
    {
        var (registry, scopes, recorder) = Subscribed(failures: 2);
        Assert.Equal(DeliveryOutcome.Handled, (await Deliver(registry, scopes, nameof(SomethingHappened))).Outcome);

        (registry, scopes, recorder) = Subscribed(failures: 5);
        var result = await Deliver(registry, scopes, nameof(SomethingHappened));
        Assert.Equal(DeliveryOutcome.Failed, result.Outcome);
        Assert.IsType<InvalidOperationException>(result.Error);
        Assert.Empty(recorder.Seen);
    }

    [Fact]
    public async Task An_event_without_a_handler_is_skipped()
    {
        var (registry, scopes, _) = Subscribed();
        Assert.Equal(DeliveryOutcome.NoHandler, (await Deliver(registry, scopes, "SomethingElse")).Outcome);
    }

    [Fact]
    public void A_new_subscription_gets_one_rule_per_event_and_loses_the_catch_all()
    {
        var plan = SubscriptionRules.Plan([new ExistingRule("$Default", null)], ["RideScheduled", "RideCancelled"]);
        Assert.Equal([("RideScheduled", "RideScheduled"), ("RideCancelled", "RideCancelled")], plan.ToCreate);
        Assert.Equal(["$Default"], plan.ToDelete);
    }

    [Fact]
    public void Rules_already_in_place_are_kept_and_stale_or_wrong_ones_replaced()
    {
        var plan = SubscriptionRules.Plan(
            [new ExistingRule("RideScheduled", "RideScheduled"), new ExistingRule("RideCancelled", "Other"), new ExistingRule("OldEvent", "OldEvent")],
            ["RideScheduled", "RideCancelled"]);
        Assert.Equal([("RideCancelled", "RideCancelled")], plan.ToCreate);
        Assert.Equal(["RideCancelled", "OldEvent"], plan.ToDelete);
    }

    [Fact]
    public void Long_event_names_fit_the_rule_name_limit()
    {
        var name = new string('E', 70);
        Assert.Equal(SubscriptionRules.MaxRuleNameLength, SubscriptionRules.RuleName(name).Length);
    }

    [Fact]
    public void An_outgoing_message_carries_its_id_and_event_name()
    {
        var id = Guid.NewGuid();
        var message = ServiceBusMessagePublisher.ToServiceBusMessage(new OutgoingMessage(id, "RideScheduled", "{\"a\":1}"));
        Assert.Equal(id.ToString(), message.MessageId);
        Assert.Equal("RideScheduled", message.Subject);
        Assert.Equal("application/json", message.ContentType);
        Assert.Equal("{\"a\":1}", message.Body.ToString());
    }

    [Theory]
    [InlineData("ServiceBus:FullyQualifiedNamespace", "bbg.servicebus.windows.net", "ServiceBusMessagePublisher", "ServiceBusConsumerService")]
    [InlineData("ServiceBus:ConnectionString", "Endpoint=sb://localhost/;SharedAccessKeyName=k;SharedAccessKey=s", "ServiceBusMessagePublisher", "ServiceBusConsumerService")]
    [InlineData("Unrelated", "x", "RabbitMqMessagePublisher", "RabbitMqConsumerService")]
    public void The_broker_follows_the_configuration(string key, string value, string publisher, string consumer)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [key] = value }).Build();
        var services = new ServiceCollection();
        services.AddMessaging(configuration).Subscribe<SomethingHappened, SomethingHandler>();

        Assert.Equal(publisher, services.Single(d => d.ServiceType == typeof(IMessagePublisher)).ImplementationType!.Name);
        Assert.Equal(consumer, services.Single(d => d.ServiceType == typeof(IHostedService)).ImplementationType!.Name);
    }
}
