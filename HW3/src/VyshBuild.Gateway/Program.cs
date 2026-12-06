using Microsoft.AspNetCore.Http.Features;
using VyshBuild.Contracts;
using VyshBuild.Gateway;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = UploadLimits.MaxRequestBytes);
builder.Services.Configure<FormOptions>(options => options.MultipartBodyLengthLimit = UploadLimits.MaxRequestBytes);
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();

builder.Services.AddHttpClient("Store", client =>
{
    client.BaseAddress = new Uri(builder.Configuration["Services:Store"]!);
    client.Timeout = TimeSpan.FromSeconds(8);
});
builder.Services.AddHttpClient("Analyze", client =>
{
    client.BaseAddress = new Uri(builder.Configuration["Services:Analyze"]!);
    client.Timeout = TimeSpan.FromSeconds(25);
});

var app = builder.Build();
app.UseExceptionHandler();

app.MapOpenApi();
app.UseSwaggerUI(SwaggerDocumentation.Configure);

app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();
app.MapSubmissionEndpoints();
app.Run();
