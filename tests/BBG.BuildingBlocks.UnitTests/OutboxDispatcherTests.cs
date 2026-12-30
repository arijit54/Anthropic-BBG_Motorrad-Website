using System.Collections.Concurrent;
using BBG.BuildingBlocks.Messaging.Abstractions;
using BBG.BuildingBlocks.Messaging.Outbox.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace BBG.BuildingBlocks.UnitTests;

public sealed class OutboxDispatcherTests : IAsyncLifetime
{
    private sealed record Happened(string What) : IntegrationEvent;

    private sealed class Db(DbContextOptions<Db> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.AddOutboxMessages();
    }

    private sealed class Publisher : IMessagePublisher
    {
        public ConcurrentQueue<OutgoingMessage> Sent { get; } = [];
        public int Failures;
        public Task PublishAsync(OutgoingMessage message, CancellationToken cancellationToken)
        {
            if (Interlocked.Decrement(ref Failures) >= 0) throw new InvalidOperationException("broker away");
            Sent.Enqueue(message);
            return Task.CompletedTask;
        }
    }

    private readonly Publisher _publisher = new();
    private IHost _host = null!;

    public async Task InitializeAsync()
    {
        var name = Guid.NewGuid().ToString();
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Outbox:PollingInterval"] = "00:00:00.05", ["Outbox:IdlePollingInterval"] = "01:00:00"
        });
        builder.Services.AddDbContext<Db>(o => o.UseInMemoryDatabase(name));
        builder.Services.AddSingleton<IMessagePublisher>(_publisher);
        builder.Services.AddEfCoreOutbox<Db>(builder.Configuration);
        _host = builder.Build();
        await _host.StartAsync();
        await Task.Delay(300); // the first look, at start, finds nothing; from here the next one is an hour away
    }

    public async Task DisposeAsync()
    {
        await _host.StopAsync();
        _host.Dispose();
    }

    private async Task Queue(TimeSpan commitAfter)
    {
        await using var scope = _host.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<IIntegrationEventOutbox>().Enqueue(new Happened("x"));
        await Task.Delay(commitAfter);
        await scope.ServiceProvider.GetRequiredService<Db>().SaveChangesAsync();
    }

    private async Task<bool> SentWithin(int count, double seconds)
    {
        for (var until = DateTime.UtcNow.AddSeconds(seconds); DateTime.UtcNow < until; await Task.Delay(20))
        {
            if (_publisher.Sent.Count >= count) return true;
        }
        return false;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(600)] // committed well after it was queued
    public async Task A_queued_message_goes_out_at_once_although_the_idle_check_is_far_away(int commitAfterMs)
    {
        await Queue(TimeSpan.FromMilliseconds(commitAfterMs));
        Assert.True(await SentWithin(1, 5));
    }

    [Fact]
    public async Task A_message_the_broker_refused_is_tried_again_soon()
    {
        _publisher.Failures = 2;
        await Queue(TimeSpan.Zero);
        Assert.True(await SentWithin(1, 5));
    }

    [Fact]
    public async Task Several_messages_are_each_sent_once()
    {
        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Queue(TimeSpan.Zero)));
        Assert.True(await SentWithin(5, 5));
        await Task.Delay(200);
        Assert.Equal(5, _publisher.Sent.Count);
    }
}
