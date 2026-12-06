using Microsoft.EntityFrameworkCore;

namespace BBG.BuildingBlocks.Messaging.Outbox.EntityFrameworkCore;

public static class OutboxModelBuilderExtensions
{
    public static ModelBuilder AddOutboxMessages(this ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<OutboxMessage>(b =>
        {
            b.ToTable("outbox_messages");
            b.HasKey(x => x.Id);
            b.Property(x => x.EventName).HasMaxLength(200).IsRequired();
            b.Property(x => x.Payload).IsRequired();
            b.Property(x => x.LastError).HasMaxLength(2000);
            b.HasIndex(x => new { x.ProcessedOn, x.OccurredOn });
        });
        return modelBuilder;
    }
}
