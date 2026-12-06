using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using VyshBuild.Analyze;
using VyshBuild.Contracts;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddProblemDetails();
builder.Services.AddDbContext<BuildDbContext>(options => options.UseNpgsql(
    builder.Configuration.GetConnectionString("BuildDb")
        ?? throw new InvalidOperationException("Set ConnectionStrings:BuildDb.")));
builder.Services.AddHttpClient("Store", client =>
{
    client.BaseAddress = new Uri(builder.Configuration["Services:Store"]!);
    client.Timeout = TimeSpan.FromSeconds(8);
    client.MaxResponseContentBufferSize = UploadLimits.MaxFileBytes;
});

var app = builder.Build();
app.UseExceptionHandler(handler => handler.Run(async context =>
{
    var exception = context.Features.Get<IExceptionHandlerFeature>()?.Error;
    var problem = exception switch
    {
        ServiceCallException service => Results.Problem(
            statusCode: service.StatusCode,
            title: service.Message,
            extensions: new Dictionary<string, object?> { ["service"] = service.Service }),
        NpgsqlException { IsTransient: true } or DbUpdateException { InnerException: NpgsqlException { IsTransient: true } }
            => Results.Problem(
                statusCode: 503,
                title: "PostgreSQL недоступен.",
                extensions: new Dictionary<string, object?> { ["service"] = "PostgreSQL" }),
        _ => Results.Problem(statusCode: 500, title: "Не удалось выполнить обработку отчёта.")
    };

    await problem.ExecuteAsync(context);
}));

app.MapPost("/analyses", async (
    AnalyzeRequest request, IHttpClientFactory clients, BuildDbContext database, CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.StudentId) || !AssignmentIdRules.IsValid(request.AssignmentId) ||
        request.StudentId.Length > UploadLimits.MaxIdentifierLength ||
        request.ArtifactId == Guid.Empty)
    {
        return Results.BadRequest();
    }

    var submittedAt = DateTimeOffset.UtcNow;
    using var store = clients.CreateClient("Store");
    using var download = new HttpRequestMessage(HttpMethod.Get, $"/artifacts/{request.ArtifactId}");
    using var artifact = await ServiceHttp.SendAsync(store, download, "Store", cancellationToken);
    var fileBytes = await artifact.Content.ReadAsByteArrayAsync(cancellationToken);
    using var file = new MemoryStream(fileBytes, writable: false);
    var report = ZipBuildCheck.Check(file);

    var submission = new Submission
    {
        Id = Guid.NewGuid(),
        StudentId = request.StudentId,
        AssignmentId = request.AssignmentId,
        ArtifactId = request.ArtifactId,
        SubmittedAt = submittedAt,
        Report = new StoredBuildReport { Success = report.Success, Details = report.Details }
    };

    database.Submissions.Add(submission);
    await database.SaveChangesAsync(cancellationToken);

    return Results.Created($"/submissions/{submission.Id}/report", submission.ToResponse());
});

app.MapGet("/submissions/{submissionId:guid}/report", async (
    Guid submissionId, BuildDbContext database, CancellationToken cancellationToken) =>
{
    var submission = await database.Submissions.AsNoTracking().Include(item => item.Report)
        .SingleOrDefaultAsync(item => item.Id == submissionId, cancellationToken);

    return submission is null ? Results.NotFound() : Results.Ok(submission.ToResponse());
});

app.MapGet("/assignments/{assignmentId}/reports", async (
    string assignmentId, BuildDbContext database, CancellationToken cancellationToken) =>
{
    var submissions = await database.Submissions.AsNoTracking().Include(item => item.Report)
        .Where(item => item.AssignmentId == assignmentId)
        .OrderByDescending(item => item.SubmittedAt)
        .ThenBy(item => item.Id)
        .ToListAsync(cancellationToken);

    return Results.Ok(submissions.Select(item => item.ToResponse()).ToArray());
});

app.MapGet("/assignments/{assignmentId}/reports/summary", async (
    string assignmentId, BuildDbContext database, CancellationToken cancellationToken) =>
{
    var counts = await database.Submissions
        .Where(item => item.AssignmentId == assignmentId)
        .GroupBy(item => item.AssignmentId)
        .Select(group => new
        {
            Total = group.Count(),
            Passed = group.Count(item => item.Report.Success)
        })
        .SingleOrDefaultAsync(cancellationToken);

    var total = counts?.Total ?? 0;
    var passed = counts?.Passed ?? 0;
    return Results.Ok(new AssignmentReportSummary(assignmentId, total, passed, total - passed));
});

await using (var scope = app.Services.CreateAsyncScope())
{
    await scope.ServiceProvider.GetRequiredService<BuildDbContext>().Database.EnsureCreatedAsync();
}

app.Run();
