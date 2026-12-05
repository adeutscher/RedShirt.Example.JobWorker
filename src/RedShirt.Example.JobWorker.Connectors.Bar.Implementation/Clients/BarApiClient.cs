using RedShirt.Example.JobWorker.Connectors.Bar.Core.Exceptions;
using RedShirt.Example.JobWorker.Connectors.Bar.Core.Models;
using RedShirt.Example.JobWorker.Connectors.Bar.Implementation.Exceptions;
using RedShirt.Example.JobWorker.Connectors.Bar.Implementation.Models.Requests;
using RedShirt.Example.JobWorker.Connectors.Bar.Implementation.Models.Responses;
using RedShirt.Example.JobWorker.Connectors.Common.Http.Extensions;
using System.Net;
using System.Text;
using System.Text.Json;

namespace RedShirt.Example.JobWorker.Connectors.Bar.Implementation.Clients;

internal interface IBarApiClient : IDisposable
{
    Task<CreateBarConnectorResponse> CreateBarAsync(CreateBarConnectorRequest request,
        CancellationToken cancellationToken = default);

    Task<GetBarConnectorResponse> GetBarByIdAsync(int id, CancellationToken cancellationToken = default);
}

/// <summary>
///     HTTP transport for the Bar dependency. Failures surface as raw framework exceptions
///     (<see cref="HttpRequestException" />, <see cref="JsonException" />, timeouts, etc.),
///     except get-by-id HTTP 404 which surfaces as <see cref="BarRecordNotFoundException" />,
///     HTTP 429 which surfaces as <see cref="BarRateLimitedException" />, and HTTP 503 with a <c>Retry-After</c>
///     header which surfaces as <see cref="BarTemporarilyUnavailableException" />. Both carry the dependency's retry
///     hint so <see cref="Services.BarConnector" /> can wait it out.
/// </summary>
internal sealed class BarApiClient(HttpClient httpClient, string baseUrl) : IBarApiClient
{
    private static void EnsureSuccessOrThrow(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var retryAfter = response.GetRetryAfter(DateTimeOffset.UtcNow);

        if (response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            throw new BarRateLimitedException(retryAfter);
        }

        // A 503 without a hint is treated like any other transient failure, so it uses up the retry budget
        // instead of waiting indefinitely on an outage with no stated end.
        if (response.StatusCode == HttpStatusCode.ServiceUnavailable && retryAfter is not null)
        {
            throw new BarTemporarilyUnavailableException(retryAfter);
        }

        throw new HttpRequestException(
            $"Response status code does not indicate success: {(int) response.StatusCode} ({response.StatusCode}).",
            null,
            response.StatusCode);
    }

    /// <summary>
    ///     Disposes the underlying <see cref="HttpClient" />. For a pooled client from <see cref="IHttpClientFactory" />
    ///     this leaves the shared handler open. For a client-per-request client it closes the connection.
    /// </summary>
    public void Dispose()
    {
        httpClient.Dispose();
    }

    public async Task<CreateBarConnectorResponse> CreateBarAsync(CreateBarConnectorRequest request,
        CancellationToken cancellationToken = default)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri($"{baseUrl.TrimEnd('/')}/api/bar"));
        message.Content = new StringContent(JsonSerializer.Serialize(new InternalBarCreateRequest
        {
            Name = request.Name
        }), Encoding.UTF8, "application/json");

        using var response = await httpClient.SendAsync(message, cancellationToken);
        EnsureSuccessOrThrow(response);

        var stringResponse = await response.Content.ReadAsStringAsync(cancellationToken);
        var responseObject = JsonSerializer.Deserialize<InternalBarCreateResponse>(stringResponse);
        if (responseObject is null)
        {
            throw new JsonException("Bar API create response body deserialized to null.");
        }

        return new CreateBarConnectorResponse
        {
            Id = responseObject.Id,
            Name = responseObject.Name
        };
    }

    public async Task<GetBarConnectorResponse> GetBarByIdAsync(int id,
        CancellationToken cancellationToken = default)
    {
        using var message = new HttpRequestMessage(HttpMethod.Get,
            new Uri($"{baseUrl.TrimEnd('/')}/api/bar/{id}"));

        using var response = await httpClient.SendAsync(message, cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            throw new BarRecordNotFoundException(id);
        }

        EnsureSuccessOrThrow(response);

        var stringResponse = await response.Content.ReadAsStringAsync(cancellationToken);
        var responseObject = JsonSerializer.Deserialize<InternalBarGetResponse>(stringResponse);
        if (responseObject is null)
        {
            throw new JsonException("Bar API get response body deserialized to null.");
        }

        return new GetBarConnectorResponse
        {
            Id = responseObject.Id,
            Name = responseObject.Name
        };
    }
}