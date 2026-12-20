using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace VyshMarket.Messaging;

public sealed class RabbitConsumer<T>(
    string queue,
    IServiceScopeFactory scopes,
    RabbitMq rabbitMq,
    ILogger<RabbitConsumer<T>> logger) : BackgroundService where T : class
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var connection = await rabbitMq.ConnectAsync(stoppingToken);
                await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
                await RabbitMq.DeclareQueuesAsync(channel, stoppingToken);
                await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false,
                    cancellationToken: stoppingToken);

                var consumer = new AsyncEventingBasicConsumer(channel);
                var disconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                consumer.ShutdownAsync += (_, _) =>
                {
                    disconnected.TrySetResult();
                    return Task.CompletedTask;
                };
                consumer.UnregisteredAsync += (_, _) =>
                {
                    disconnected.TrySetResult();
                    return Task.CompletedTask;
                };
                consumer.ReceivedAsync += async (_, delivery) =>
                {
                    try
                    {
                        await HandleDeliveryAsync(channel, delivery, stoppingToken);
                    }
                    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                    {
                        // Closing the channel requeues an unacknowledged delivery.
                    }
                    catch (Exception exception)
                    {
                        logger.LogWarning(exception, "Delivery acknowledgement failed; reconnecting.");
                        disconnected.TrySetResult();
                    }
                };

                await channel.BasicConsumeAsync(queue: queue, autoAck: false, consumer: consumer,
                    cancellationToken: stoppingToken);
                logger.LogInformation("Consuming {Queue}.", queue);
                while (connection.IsOpen && channel.IsOpen && !disconnected.Task.IsCompleted)
                {
                    stoppingToken.ThrowIfCancellationRequested();
                    await Task.WhenAny(disconnected.Task, Task.Delay(1000, stoppingToken));
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "Consumer of {Queue} will reconnect.", queue);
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

    private async Task HandleDeliveryAsync(
        IChannel channel, BasicDeliverEventArgs delivery, CancellationToken cancellationToken)
    {
        try
        {
            var message = JsonSerializer.Deserialize<T>(delivery.Body.Span, OutboxMessage.JsonOptions)
                ?? throw new InvalidDataException("Null message.");

            await using var scope = scopes.CreateAsyncScope();
            var handler = scope.ServiceProvider.GetRequiredService<IMessageHandler<T>>();
            await handler.HandleAsync(message, cancellationToken);
        }
        catch (Exception exception) when (exception is JsonException or InvalidDataException)
        {
            logger.LogError(exception, "Invalid message in {Queue}; moving it to the dead-letter queue.", queue);
            await channel.BasicRejectAsync(delivery.DeliveryTag, requeue: false, cancellationToken: cancellationToken);
            return;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Processing {Queue} failed; message will be requeued.", queue);
            await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
            await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: true,
                cancellationToken: cancellationToken);
            return;
        }

        // The handler has already committed every database change.
        await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, cancellationToken: cancellationToken);
    }
}
