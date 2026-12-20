using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;
using VyshMarket.Contracts;
using VyshMarket.Messaging;
using VyshMarket.Orders;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi(options =>
    options.AddDocumentTransformer((document, _, _) =>
    {
        document.Servers = [new OpenApiServer { Url = "/" }];
        return Task.CompletedTask;
    }));
builder.Services.AddDbContext<OrdersDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("Database")));
builder.Services.AddSingleton(new RabbitMq(builder.Configuration["RabbitMq:Url"]!));
builder.Services.AddHostedService<OutboxPublisher<OrdersDbContext>>();
builder.Services.AddRabbitConsumer<PaymentCompleted, PaymentResultHandler>(QueueNames.PaymentResults);

var app = builder.Build();
app.UseExceptionHandler();
app.MapOpenApi();
app.MapOrderEndpoints();

await using (var scope = app.Services.CreateAsyncScope())
{
    await scope.ServiceProvider.GetRequiredService<OrdersDbContext>().Database.EnsureCreatedAsync();
}

await app.RunAsync();
