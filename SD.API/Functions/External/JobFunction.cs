using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;

namespace SD.API.Functions.External;

internal class JobFunction(JobService jobService)
{
    [Function("ClearExpectedMovies")]
    public async Task ClearExpectedMovies([HttpTrigger(AuthorizationLevel.Anonymous, Method.Post, Route = "job/clear-expected-movies")] HttpRequestData req, CancellationToken cancellationToken)
    {
        await jobService.ClearExpectedMovies(cancellationToken);
    }

    [Function("ProcessFollowingUpdates")]
    public async Task ProcessFollowingUpdates([HttpTrigger(AuthorizationLevel.Anonymous, Method.Post, Route = "job/process-following-updates")] HttpRequestData req, CancellationToken cancellationToken)
    {
        await jobService.ProcessFollowingUpdates(cancellationToken);
    }

    [Function("NotifyInactiveUsers")]
    public async Task NotifyInactiveUsers([HttpTrigger(AuthorizationLevel.Anonymous, Method.Post, Route = "job/notify-inactive-users")] HttpRequestData req, CancellationToken cancellationToken)
    {
        await jobService.NotifyInactiveUsers(cancellationToken);
    }

    [Function("DeleteInactiveUsers")]
    public async Task DeleteInactiveUsers([HttpTrigger(AuthorizationLevel.Anonymous, Method.Post, Route = "job/delete-inactive-users")] HttpRequestData req, CancellationToken cancellationToken)
    {
        await jobService.DeleteInactiveUsers(cancellationToken);
    }
}