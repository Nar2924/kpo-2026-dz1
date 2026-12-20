using Microsoft.EntityFrameworkCore;
using VyshMarket.Contracts;
using VyshMarket.Messaging;

namespace VyshMarket.Orders;

public sealed class PaymentResultHandler(OrdersDbContext db) : IMessageHandler<PaymentCompleted>
{
    public async Task HandleAsync(PaymentCompleted message, CancellationToken cancellationToken)
    {
        if (message.MessageId == Guid.Empty || message.OrderId <= 0 ||
            message.UserId <= 0 || message.Amount <= 0 ||
            (message.Succeeded && message.FailureReason is not null) ||
            (!message.Succeeded && message.FailureReason is not
                (PaymentFailures.AccountNotFound or PaymentFailures.InsufficientFunds)))
        {
            throw new InvalidDataException("Invalid payment result.");
        }

        var status = message.Succeeded ? OrderStatuses.Paid : OrderStatuses.Failed;
        var updated = await db.Orders
            .Where(x => x.Id == message.OrderId && x.UserId == message.UserId &&
                x.Amount == message.Amount && x.Status == OrderStatuses.Pending)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.Status, status)
                .SetProperty(x => x.FailureReason, message.FailureReason)
                .SetProperty(x => x.CompletedAt, DateTimeOffset.UtcNow), cancellationToken);

        if (updated == 1)
        {
            return;
        }

        // A redelivery of an already applied result is successful and acknowledged.
        var existing = await db.Orders.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == message.OrderId, cancellationToken);

        if (existing is not null && existing.UserId == message.UserId &&
            existing.Amount == message.Amount && existing.Status == status &&
            existing.FailureReason == message.FailureReason)
        {
            return;
        }

        throw new InvalidDataException("Payment result does not match the stored order.");
    }
}
