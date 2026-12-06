using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using VyshBuild.Contracts;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = UploadLimits.MaxRequestBytes);
builder.Services.Configure<FormOptions>(options => options.MultipartBodyLengthLimit = UploadLimits.MaxRequestBytes);
builder.Services.AddProblemDetails();

var storageDirectory = Path.GetFullPath(builder.Configuration["Storage:Path"] ?? "data/artifacts");
Directory.CreateDirectory(storageDirectory);

var app = builder.Build();
app.UseExceptionHandler();

app.MapPost("/artifacts", async ([FromForm] IFormFile file, CancellationToken cancellationToken) =>
{
    if (file.Length > UploadLimits.MaxFileBytes)
    {
        return Results.Problem(statusCode: 413, title: "Размер файла превышает 20 МиБ.");
    }

    var artifactId = Guid.NewGuid();
    var destination = ArtifactPath(artifactId);
    var temporaryPath = destination + ".upload";

    try
    {
        await using (var stream = new FileStream(
            temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous))
        {
            await file.CopyToAsync(stream, cancellationToken);
        }

        File.Move(temporaryPath, destination);
    }
    finally
    {
        File.Delete(temporaryPath);
    }

    return Results.Created($"/artifacts/{artifactId}", new StoredArtifact(artifactId));
}).DisableAntiforgery();

app.MapGet("/artifacts/{artifactId:guid}", (Guid artifactId) =>
{
    var path = ArtifactPath(artifactId);
    return File.Exists(path) ? Results.File(path, "application/octet-stream") : Results.NotFound();
});

app.Run();

string ArtifactPath(Guid artifactId) => Path.Combine(storageDirectory, artifactId.ToString("N"));
