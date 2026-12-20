using Microsoft.EntityFrameworkCore;
using VyshMarket.Contracts;
using VyshMarket.Messaging;

namespace VyshMarket.Payments;

public sealed class PaymentRequestHandler(PaymentsDbContext db) : IMessageHandler<PaymentRequested>
{
    public async Task HandleAsync(PaymentRequested message, CancellationToken cancellationToken)
    {
        if (message.MessageId == Guid.Empty || message.OrderId <= 0 ||
            message.UserId <= 0 || message.Amount <= 0)
        {
            throw new InvalidDataException("Invalid payment request.");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;

        // Inbox deduplicates messages. A concurrent insert waits for the other transaction.
        var received = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO inbox (message_id, received_at)
            VALUES ({message.MessageId}, {now})
            ON CONFLICT (message_id) DO NOTHING
            """, cancellationToken);

        if (received == 0)
        {
            await transaction.CommitAsync(cancellationToken);
            return;
        }

        // Claim the business key BEFORE debiting money, even if a duplicate has a new message id.
        var claimed = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO payments (order_id, user_id, amount, succeeded, created_at)
            VALUES ({message.OrderId}, {message.UserId}, {message.Amount}, FALSE, {now})
            ON CONFLICT (order_id) DO NOTHING
            """, cancellationToken);

        if (claimed == 0)
        {
            var existing = await db.Payments.AsNoTracking()
                .SingleAsync(x => x.OrderId == message.OrderId, cancellationToken);
            if (existing.UserId != message.UserId || existing.Amount != message.Amount)
            {
                throw new InvalidDataException("Payment request conflicts with an existing order.");
            }

            // The original result and its outbox row were committed together.
            await transaction.CommitAsync(cancellationToken);
            return;
        }

        var debited = await db.Accounts
            .Where(x => x.UserId == message.UserId && x.Balance >= message.Amount)
            .ExecuteUpdateAsync(setters =>
                setters.SetProperty(x => x.Balance, x => x.Balance - message.Amount), cancellationToken);

        var succeeded = debited == 1;
        string? failureReason = null;
        if (!succeeded)
        {
            var accountExists = await db.Accounts.AnyAsync(x => x.UserId == message.UserId, cancellationToken);
            failureReason = accountExists ? PaymentFailures.InsufficientFunds : PaymentFailures.AccountNotFound;
        }

        var payment = await db.Payments.SingleAsync(x => x.OrderId == message.OrderId, cancellationToken);
        payment.Succeeded = succeeded;
        payment.FailureReason = failureReason;

        var result = new PaymentCompleted(
            Guid.NewGuid(), message.OrderId, message.UserId, message.Amount, succeeded, failureReason);
        db.Outbox.Add(OutboxMessage.Create(result.MessageId, QueueNames.PaymentResults, result));

        // Inbox, payment record, debit and payment result are all committed atomically.
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
