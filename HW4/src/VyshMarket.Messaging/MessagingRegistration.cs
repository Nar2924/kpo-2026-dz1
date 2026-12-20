using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace VyshMarket.Messaging;

public static class MessagingRegistration
{
    public static IServiceCollection AddRabbitConsumer<T, THandler>(this IServiceCollection services, string queue)
        where T : class where THandler : class, IMessageHandler<T>
    {
        services.AddScoped<IMessageHandler<T>, THandler>();
        services.AddHostedService<RabbitConsumer<T>>(provider => new RabbitConsumer<T>(
            queue,
            provider.GetRequiredService<IServiceScopeFactory>(),
            provider.GetRequiredService<RabbitMq>(),
            provider.GetRequiredService<ILogger<RabbitConsumer<T>>>()));
        return services;
    }
}
