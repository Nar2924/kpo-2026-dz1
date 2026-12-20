using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace VyshMarket.Messaging;

public sealed class OutboxMessage
{
    public Guid Id { get; set; }
    public string Queue { get; set; } = "";
    public string Payload { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }

    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static OutboxMessage Create<T>(Guid id, string queue, T message) => new()
    {
        Id = id,
        Queue = queue,
        Payload = JsonSerializer.Serialize(message, JsonOptions),
        CreatedAt = DateTimeOffset.UtcNow
    };

    public static void Configure(EntityTypeBuilder<OutboxMessage> entity)
    {
        entity.ToTable("outbox");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(x => x.Queue).HasColumnName("queue").IsRequired();
        entity.Property(x => x.Payload).HasColumnName("payload").IsRequired();
        entity.Property(x => x.CreatedAt).HasColumnName("created_at");
        entity.Property(x => x.PublishedAt).HasColumnName("published_at");
        entity.HasIndex(x => new { x.CreatedAt, x.Id }).HasFilter("published_at IS NULL");
    }
}
