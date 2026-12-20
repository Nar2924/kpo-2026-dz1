namespace VyshMarket.Contracts;

// All amounts are expressed as integer kopecks.
public sealed record MoneyRequest(long Amount);
public sealed record AccountResponse(long UserId, long Balance);

public sealed record OrderResponse(
    long OrderId,
    long UserId,
    long Amount,
    string Status,
    string? FailureReason,
    DateTimeOffset CreatedAt,
    DateTimeOffset? CompletedAt);

public sealed record PaymentRequested(Guid MessageId, long OrderId, long UserId, long Amount);

public sealed record PaymentCompleted(
    Guid MessageId,
    long OrderId,
    long UserId,
    long Amount,
    bool Succeeded,
    string? FailureReason);

public static class OrderStatuses
{
    public const string Pending = "Pending";
    public const string Paid = "Paid";
    public const string Failed = "Failed";
}

public static class PaymentFailures
{
    public const string AccountNotFound = "AccountNotFound";
    public const string InsufficientFunds = "InsufficientFunds";
}

public static class QueueNames
{
    public const string PaymentRequests = "payment.requests";
    public const string PaymentResults = "payment.results";
}
