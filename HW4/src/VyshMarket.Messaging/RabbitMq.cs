using RabbitMQ.Client;
using VyshMarket.Contracts;

namespace VyshMarket.Messaging;

public sealed class RabbitMq(string url)
{
    public Task<IConnection> ConnectAsync(CancellationToken cancellationToken)
    {
        var factory = new ConnectionFactory
        {
            Uri = new Uri(url),
            AutomaticRecoveryEnabled = false,
            RequestedConnectionTimeout = TimeSpan.FromSeconds(5),
            ContinuationTimeout = TimeSpan.FromSeconds(5),
            RequestedHeartbeat = TimeSpan.FromSeconds(15)
        };

        return factory.CreateConnectionAsync(cancellationToken);
    }

    public static async Task DeclareQueuesAsync(IChannel channel, CancellationToken cancellationToken)
    {
        foreach (var queue in new[] { QueueNames.PaymentRequests, QueueNames.PaymentResults })
        {
            await channel.QueueDeclareAsync(queue + ".dead", durable: true, exclusive: false,
                autoDelete: false, arguments: null, cancellationToken: cancellationToken);

            var arguments = new Dictionary<string, object?>
            {
                ["x-dead-letter-exchange"] = "",
                ["x-dead-letter-routing-key"] = queue + ".dead"
            };

            await channel.QueueDeclareAsync(queue, durable: true, exclusive: false,
                autoDelete: false, arguments: arguments, cancellationToken: cancellationToken);
        }
    }
}
