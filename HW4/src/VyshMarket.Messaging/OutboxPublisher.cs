using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;

namespace VyshMarket.Messaging;

public sealed class OutboxPublisher<TContext>(
    IServiceScopeFactory scopes,
    RabbitMq rabbitMq,
    ILogger<OutboxPublisher<TContext>> logger) : BackgroundService where TContext : DbContext
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var connection = await rabbitMq.ConnectAsync(stoppingToken);
                var options = new CreateChannelOptions(
                    publisherConfirmationsEnabled: true,
                    publisherConfirmationTrackingEnabled: true);
                await using var channel = await connection.CreateChannelAsync(options, stoppingToken);
                await RabbitMq.DeclareQueuesAsync(channel, stoppingToken);

                while (channel.IsOpen && !stoppingToken.IsCancellationRequested)
                {
                    if (!await PublishOneAsync(channel, stoppingToken))
                    {
                        await Task.Delay(TimeSpan.FromMilliseconds(250), stoppingToken);
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "Outbox publisher will reconnect and retry.");
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
        }
    }

    private async Task<bool> PublishOneAsync(IChannel channel, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // Only one publisher can claim this pending row at a time.
        var pending = await db.Set<OutboxMessage>().FromSqlRaw("""
            SELECT id, queue, payload, created_at, published_at
            FROM outbox
            WHERE published_at IS NULL
            ORDER BY created_at, id
            LIMIT 1
            FOR UPDATE SKIP LOCKED
            """).ToListAsync(cancellationToken);

        var message = pending.SingleOrDefault();
        if (message is null)
        {
            await transaction.CommitAsync(cancellationToken);
            return false;
        }

        var properties = new BasicProperties
        {
            Persistent = true,
            ContentType = "application/json",
            MessageId = message.Id.ToString()
        };

        // A confirmed, routable publish must precede marking the row as sent.
        using var publishTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        publishTimeout.CancelAfter(TimeSpan.FromSeconds(10));
        await channel.BasicPublishAsync(exchange: "", routingKey: message.Queue,
            mandatory: true, basicProperties: properties, body: Encoding.UTF8.GetBytes(message.Payload),
            cancellationToken: publishTimeout.Token);

        message.PublishedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        logger.LogInformation("Published {MessageId} to {Queue}.", message.Id, message.Queue);
        return true;
    }
}
