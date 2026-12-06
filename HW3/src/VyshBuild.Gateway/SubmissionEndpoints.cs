using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using VyshBuild.Contracts;

namespace VyshBuild.Gateway;

public static class SubmissionEndpoints
{
    public static void MapSubmissionEndpoints(this WebApplication app)
    {
        app.MapPost("/submissions", SubmitAsync)
            .DisableAntiforgery()
            .WithSummary("Загрузить работу и дождаться проверки")
            .Produces<SubmissionResponse>(201)
            .ProducesProblem(400)
            .ProducesProblem(413)
            .ProducesProblem(502)
            .ProducesProblem(503)
            .ProducesProblem(504);

        app.MapGet("/submissions/{submissionId:guid}/report", GetReportAsync)
            .WithSummary("Получить отчёт по идентификатору сдачи")
            .Produces<SubmissionResponse>()
            .ProducesProblem(404)
            .ProducesProblem(502)
            .ProducesProblem(503)
            .ProducesProblem(504);

        app.MapGet("/assignments/{assignmentId}/reports", GetAssignmentReportsAsync)
            .WithSummary("Получить все отчёты по заданию")
            .Produces<SubmissionResponse[]>()
            .ProducesProblem(400)
            .ProducesProblem(502)
            .ProducesProblem(503)
            .ProducesProblem(504);

        app.MapGet("/assignments/{assignmentId}/reports/summary", GetAssignmentSummaryAsync)
            .WithSummary("Получить сводку по заданию")
            .WithDescription("Возвращает общее число сдач и количество пройденных и непройденных проверок.")
            .Produces<AssignmentReportSummary>()
            .ProducesProblem(400)
            .ProducesProblem(502)
            .ProducesProblem(503)
            .ProducesProblem(504);
    }

    private static async Task<IResult> SubmitAsync(
        [FromForm] string? studentId,
        [FromForm] string? assignmentId,
        [FromForm] IFormFile? file,
        IHttpClientFactory clients,
        CancellationToken cancellationToken)
    {
        studentId = studentId?.Trim();
        assignmentId = assignmentId?.Trim();

        if (string.IsNullOrEmpty(studentId) || string.IsNullOrEmpty(assignmentId) || file is null)
        {
            return Results.Problem(statusCode: 400, title: "Укажите studentId, assignmentId и приложите файл.");
        }

        if (studentId.Length > UploadLimits.MaxIdentifierLength)
        {
            return Results.Problem(statusCode: 400, title: "Идентификатор студента должен содержать не более 100 символов.");
        }

        if (!AssignmentIdRules.IsValid(assignmentId))
        {
            return InvalidAssignmentId();
        }

        if (file.Length > UploadLimits.MaxFileBytes)
        {
            return Results.Problem(statusCode: 413, title: "Размер файла превышает 20 МиБ.");
        }

        try
        {
            using var store = clients.CreateClient("Store");
            using var uploadRequest = new HttpRequestMessage(HttpMethod.Post, "/artifacts");
            var parts = new MultipartFormDataContent();
            uploadRequest.Content = parts;
            parts.Add(new StreamContent(file.OpenReadStream()), "file", "submission.zip");

            using var uploadResponse = await ServiceHttp.SendAsync(store, uploadRequest, "Store", cancellationToken);
            var artifact = await ServiceHttp.ReadJsonAsync<StoredArtifact>(uploadResponse, "Store", cancellationToken);

            using var analyze = clients.CreateClient("Analyze");
            using var analyzeRequest = new HttpRequestMessage(HttpMethod.Post, "/analyses");
            analyzeRequest.Content = JsonContent.Create(new AnalyzeRequest(studentId, assignmentId, artifact.ArtifactId));

            using var analyzeResponse = await ServiceHttp.SendAsync(analyze, analyzeRequest, "Analyze", cancellationToken);
            var submission = await ServiceHttp.ReadJsonAsync<SubmissionResponse>(analyzeResponse, "Analyze", cancellationToken);

            return Results.Created($"/submissions/{submission.SubmissionId}/report", submission);
        }
        catch (ServiceCallException exception)
        {
            return ServiceProblem(exception);
        }
    }

    private static async Task<IResult> GetReportAsync(
        Guid submissionId, IHttpClientFactory clients, CancellationToken cancellationToken)
    {
        return await GetFromAnalyzeAsync<SubmissionResponse>(
            $"/submissions/{submissionId}/report", clients, cancellationToken, allowNotFound: true);
    }

    private static Task<IResult> GetAssignmentReportsAsync(
        string assignmentId, IHttpClientFactory clients, CancellationToken cancellationToken)
    {
        return GetAssignmentDataAsync<SubmissionResponse[]>(assignmentId, "reports", clients, cancellationToken);
    }

    private static Task<IResult> GetAssignmentSummaryAsync(
        string assignmentId, IHttpClientFactory clients, CancellationToken cancellationToken)
    {
        return GetAssignmentDataAsync<AssignmentReportSummary>(
            assignmentId, "reports/summary", clients, cancellationToken);
    }

    private static Task<IResult> GetAssignmentDataAsync<T>(
        string assignmentId, string route, IHttpClientFactory clients, CancellationToken cancellationToken)
        where T : class
    {
        return AssignmentIdRules.IsValid(assignmentId)
            ? GetFromAnalyzeAsync<T>($"/assignments/{Uri.EscapeDataString(assignmentId)}/{route}", clients, cancellationToken)
            : Task.FromResult(InvalidAssignmentId());
    }

    private static async Task<IResult> GetFromAnalyzeAsync<T>(
        string path, IHttpClientFactory clients, CancellationToken cancellationToken, bool allowNotFound = false)
        where T : class
    {
        try
        {
            using var analyze = clients.CreateClient("Analyze");
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            using var response = await ServiceHttp.SendAsync(analyze, request, "Analyze", cancellationToken, allowNotFound);

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return Results.Problem(statusCode: 404, title: "Отчёт по этой сдаче не найден.");
            }

            return Results.Ok(await ServiceHttp.ReadJsonAsync<T>(response, "Analyze", cancellationToken));
        }
        catch (ServiceCallException exception)
        {
            return ServiceProblem(exception);
        }
    }

    private static IResult ServiceProblem(ServiceCallException exception) => Results.Problem(
        statusCode: exception.StatusCode,
        title: exception.Message,
        extensions: new Dictionary<string, object?> { ["service"] = exception.Service });

    private static IResult InvalidAssignmentId() => Results.Problem(
        statusCode: 400, title: "Укажите корректный идентификатор задания, например ДЗ-3.");
}
