using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;
using VyshMarket.Contracts;
using VyshMarket.Messaging;
using VyshMarket.Payments;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi(options =>
    options.AddDocumentTransformer((document, _, _) =>
    {
        document.Servers = [new OpenApiServer { Url = "/" }];
        return Task.CompletedTask;
    }));
builder.Services.AddDbContext<PaymentsDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("Database")));
builder.Services.AddSingleton(new RabbitMq(builder.Configuration["RabbitMq:Url"]!));
builder.Services.AddHostedService<OutboxPublisher<PaymentsDbContext>>();
builder.Services.AddRabbitConsumer<PaymentRequested, PaymentRequestHandler>(QueueNames.PaymentRequests);

var app = builder.Build();
app.UseExceptionHandler();
app.MapOpenApi();
app.MapAccountEndpoints();

await using (var scope = app.Services.CreateAsyncScope())
{
    await scope.ServiceProvider.GetRequiredService<PaymentsDbContext>().Database.EnsureCreatedAsync();
}

await app.RunAsync();
