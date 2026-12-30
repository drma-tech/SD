using Microsoft.Azure.Functions.Worker.Http;
using System.Net;

namespace SD.API.Core
{
    public interface IHttpResponseFactory
    {
        Task<HttpResponseData> CreateResponse(HttpStatusCode status, string? message, CancellationToken cancellationToken);
    }

    public class HttpResponseFactory(HttpRequestData request) : IHttpResponseFactory
    {
        public async Task<HttpResponseData> CreateResponse(HttpStatusCode status, string? message, CancellationToken cancellationToken)
        {
            var response = request.CreateResponse(status);
            if (message.NotEmpty()) await response.WriteStringAsync(message, cancellationToken);
            return response;
        }
    }
}