using Microsoft.EntityFrameworkCore;
using VyshMarket.Contracts;
using VyshMarket.Messaging;

namespace VyshMarket.Orders;

public sealed class Order
{
    public long Id { get; set; }
    public long UserId { get; set; }
    public long Amount { get; set; }
    public string Status { get; set; } = OrderStatuses.Pending;
    public string? FailureReason { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }

    public OrderResponse ToResponse() =>
        new(Id, UserId, Amount, Status, FailureReason, CreatedAt, CompletedAt);
}

public sealed class OrdersDbContext(DbContextOptions<OrdersDbContext> options) : DbContext(options)
{
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OutboxMessage> Outbox => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var order = modelBuilder.Entity<Order>();
        order.ToTable("orders", table =>
        {
            table.HasCheckConstraint("ck_orders_amount", "amount > 0");
            table.HasCheckConstraint("ck_orders_user_id", "user_id > 0");
            table.HasCheckConstraint("ck_orders_status", "status IN ('Pending', 'Paid', 'Failed')");
        });
        order.HasKey(x => x.Id);
        order.Property(x => x.Id).HasColumnName("id").UseIdentityByDefaultColumn();
        order.Property(x => x.UserId).HasColumnName("user_id");
        order.Property(x => x.Amount).HasColumnName("amount");
        order.Property(x => x.Status).HasColumnName("status").HasMaxLength(16);
        order.Property(x => x.FailureReason).HasColumnName("failure_reason").HasMaxLength(64);
        order.Property(x => x.CreatedAt).HasColumnName("created_at");
        order.Property(x => x.CompletedAt).HasColumnName("completed_at");
        order.HasIndex(x => new { x.UserId, x.Id });

        OutboxMessage.Configure(modelBuilder.Entity<OutboxMessage>());
    }
}
