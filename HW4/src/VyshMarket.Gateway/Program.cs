var builder = WebApplication.CreateBuilder(args);
builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

var app = builder.Build();
app.UseSwaggerUI(options =>
{
    options.DocumentTitle = "ВышМаркет API";
    options.SwaggerEndpoint("/docs/orders/openapi.json", "Orders Service");
    options.SwaggerEndpoint("/docs/payments/openapi.json", "Payments Service");
});

app.MapGet("/", () => Results.Redirect("/swagger"));
app.MapReverseProxy();
await app.RunAsync();
