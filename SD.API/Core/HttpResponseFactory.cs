using Microsoft.Azure.Functions.Worker.Http;
using System.Net;

namespace SD.API.Core
{
    public interface IHttpResponseFactory
    {
        Task<HttpResponseData> CreateResponse(HttpStatusCode status, string? message, CancellationToken cancellationToken);

        Task<HttpResponseData> CreateJsonResponse(HttpStatusCode status, object value, IReadOnlyDictionary<string, string>? headers, CancellationToken cancellationToken);
    }

    public class HttpResponseFactory(HttpRequestData request) : IHttpResponseFactory
    {
        public async Task<HttpResponseData> CreateResponse(HttpStatusCode status, string? message, CancellationToken cancellationToken)
        {
            var response = request.CreateResponse(status);

            if (message.NotEmpty()) await response.WriteStringAsync(message, cancellationToken);

            return response;
        }

        public async Task<HttpResponseData> CreateJsonResponse(HttpStatusCode status, object value, IReadOnlyDictionary<string, string>? headers, CancellationToken cancellationToken)
        {
            var response = request.CreateResponse(status);

            if (headers is not null)
            {
                foreach (var header in headers)
                {
                    response.Headers.Add(header.Key, header.Value);
                }
            }

            await response.WriteAsJsonAsync(value, cancellationToken);

            return response;
        }
    }
}