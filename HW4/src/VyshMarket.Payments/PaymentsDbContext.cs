using Microsoft.EntityFrameworkCore;
using VyshMarket.Messaging;

namespace VyshMarket.Payments;

public sealed class Account
{
    public long UserId { get; set; }
    public long Balance { get; set; }
}

public sealed class Payment
{
    public long OrderId { get; set; }
    public long UserId { get; set; }
    public long Amount { get; set; }
    public bool Succeeded { get; set; }
    public string? FailureReason { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class InboxMessage
{
    public Guid MessageId { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
}

public sealed class PaymentsDbContext(DbContextOptions<PaymentsDbContext> options) : DbContext(options)
{
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<InboxMessage> Inbox => Set<InboxMessage>();
    public DbSet<OutboxMessage> Outbox => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var account = modelBuilder.Entity<Account>();
        account.ToTable("accounts", table =>
        {
            table.HasCheckConstraint("ck_accounts_balance", "balance >= 0");
            table.HasCheckConstraint("ck_accounts_user_id", "user_id > 0");
        });
        account.HasKey(x => x.UserId);
        account.Property(x => x.UserId).HasColumnName("user_id").ValueGeneratedNever();
        account.Property(x => x.Balance).HasColumnName("balance");

        var payment = modelBuilder.Entity<Payment>();
        payment.ToTable("payments", table =>
        {
            table.HasCheckConstraint("ck_payments_amount", "amount > 0");
            table.HasCheckConstraint("ck_payments_user_id", "user_id > 0");
        });
        // The business key prevents a second payment for the same order.
        payment.HasKey(x => x.OrderId);
        payment.Property(x => x.OrderId).HasColumnName("order_id").ValueGeneratedNever();
        payment.Property(x => x.UserId).HasColumnName("user_id");
        payment.Property(x => x.Amount).HasColumnName("amount");
        payment.Property(x => x.Succeeded).HasColumnName("succeeded");
        payment.Property(x => x.FailureReason).HasColumnName("failure_reason").HasMaxLength(64);
        payment.Property(x => x.CreatedAt).HasColumnName("created_at");

        var inbox = modelBuilder.Entity<InboxMessage>();
        inbox.ToTable("inbox");
        inbox.HasKey(x => x.MessageId);
        inbox.Property(x => x.MessageId).HasColumnName("message_id").ValueGeneratedNever();
        inbox.Property(x => x.ReceivedAt).HasColumnName("received_at");

        OutboxMessage.Configure(modelBuilder.Entity<OutboxMessage>());
    }
}
