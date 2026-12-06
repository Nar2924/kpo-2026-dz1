using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace VyshBuild.Contracts;

public sealed class ServiceCallException(
    string service,
    int statusCode,
    string message,
    Exception? innerException = null) : Exception(message, innerException)
{
    public string Service { get; } = service;
    public int StatusCode { get; } = statusCode;
}

public static class ServiceHttp
{
    public static async Task<HttpResponseMessage> SendAsync(
        HttpClient client,
        HttpRequestMessage request,
        string service,
        CancellationToken cancellationToken,
        bool allowNotFound = false)
    {
        HttpResponseMessage response;
        try
        {
            response = await client.SendAsync(request, cancellationToken);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ServiceCallException(service, 504, $"Сервис {service} не ответил вовремя.", exception);
        }
        catch (HttpRequestException exception)
        {
            throw new ServiceCallException(service, 503, $"Сервис {service} недоступен.", exception);
        }

        if (response.IsSuccessStatusCode || (allowNotFound && response.StatusCode == HttpStatusCode.NotFound))
        {
            return response;
        }

        using (response)
        {
            var statusCode = response.StatusCode switch
            {
                HttpStatusCode.ServiceUnavailable => 503,
                HttpStatusCode.GatewayTimeout => 504,
                _ => 502
            };

            if (service == "Analyze" && response.Content.Headers.ContentType?.MediaType == "application/problem+json")
            {
                var problem = await ReadJsonAsync<DownstreamProblem>(response, service, cancellationToken);
                if (problem.Service is "Store" or "PostgreSQL")
                {
                    service = problem.Service;
                }
            }

            var message = statusCode switch
            {
                503 => $"Сервис {service} недоступен.",
                504 => $"Сервис {service} не ответил вовремя.",
                _ => $"Сервис {service} не смог выполнить запрос."
            };

            throw new ServiceCallException(service, statusCode, message);
        }
    }

    public static async Task<T> ReadJsonAsync<T>(
        HttpResponseMessage response, string service, CancellationToken cancellationToken) where T : class
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<T>(cancellationToken)
                ?? throw new JsonException("Empty JSON response.");
        }
        catch (JsonException exception)
        {
            throw new ServiceCallException(service, 502, $"Сервис {service} вернул некорректный ответ.", exception);
        }
    }

    private sealed record DownstreamProblem(string? Service);
}
