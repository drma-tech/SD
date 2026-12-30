using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Polly;
using Polly.Extensions.Http;
using Stripe;
using System.Globalization;
using System.Net;

SentrySdk.Init(options =>
{
    options.Dsn = "https://94ae67eb3fb0bc82327607ddd9d6aebb@o4510938040041472.ingest.us.sentry.io/4510938043711488";

    options.DiagnosticLevel = SentryLevel.Warning;

    options.Release = string.Create(CultureInfo.InvariantCulture, $"sd-api@{DateTime.UtcNow:yyyy.MM.dd}");
    //options.Environment = context.HostingEnvironment.EnvironmentName;

    options.TracePropagationTargets = []; //Disable tracing because it breaks communication with external APIs.
});

var app = new HostBuilder()
    .ConfigureFunctionsWorkerDefaults(worker =>
    {
        worker.UseMiddleware<ApiMiddleware>();
    })
    .ConfigureLogging((context, logging) =>
    {
        logging.AddSentry(options =>
        {
            options.MinimumEventLevel = LogLevel.Warning;
            options.MinimumBreadcrumbLevel = LogLevel.Warning;
        });
    })
    .ConfigureAppConfiguration((hostContext, config) =>
    {
        try
        {
            if (hostContext.HostingEnvironment.IsDevelopment())
            {
                config.AddJsonFile("local.settings.json");
                config.AddUserSecrets<Program>();
            }

            var cfg = new Configurations();
            config.Build().Bind(cfg);
            ApiStartup.Configurations = cfg;

            StripeConfiguration.ApiKey = ApiStartup.Configurations.Stripe?.ApiKey;
        }
        catch (Exception ex)
        {
            SentrySdk.CaptureException(ex);

            throw;
        }
    })
    .ConfigureServices(ConfigureServices)
    .Build();

await app.RunAsync();

static void ConfigureServices(IServiceCollection services)
{
    try
    {
        //http clients

        services.AddHttpClient("apple");

        services.AddHttpClient("auth", client => { client.Timeout = TimeSpan.FromSeconds(15); });

        services.AddHttpClient("ipinfo", client => { client.Timeout = TimeSpan.FromSeconds(15); })
            .AddPolicyHandler(request => request.Method == HttpMethod.Get ? GetRetryPolicy() : Policy.NoOpAsync().AsAsyncPolicy<HttpResponseMessage>());

        services.AddHttpClient("tmdb", client => { client.Timeout = TimeSpan.FromSeconds(15); })
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AutomaticDecompression = DecompressionMethods.GZip })
            .AddPolicyHandler(request => request.Method == HttpMethod.Get ? GetRetryPolicy() : Policy.NoOpAsync().AsAsyncPolicy<HttpResponseMessage>());

        services.AddHttpClient("rapidapi")
            .AddPolicyHandler(request => request.Method == HttpMethod.Get ? GetRetryPolicy() : Policy.NoOpAsync().AsAsyncPolicy<HttpResponseMessage>());

        services.AddHttpClient("rapidapi-gzip")
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AutomaticDecompression = DecompressionMethods.GZip })
            .AddPolicyHandler(request => request.Method == HttpMethod.Get ? GetRetryPolicy() : Policy.NoOpAsync().AsAsyncPolicy<HttpResponseMessage>());

        //repositories

        services.AddSingleton(provider =>
        {
            return new CosmosClient(ApiStartup.Configurations.CosmosDB?.ConnectionString, new CosmosClientOptions
            {
                ConnectionMode = ConnectionMode.Direct,
                SerializerOptions = new CosmosSerializationOptions
                {
                    PropertyNamingPolicy = CosmosPropertyNamingPolicy.CamelCase,
                },
            });
        });
        services.AddHostedService<CosmosWarmupService>();

        services.AddSingleton<CosmosMainRepository>();
        services.AddSingleton<IMainRepository>(provider => provider.GetRequiredService<CosmosMainRepository>());
        services.AddSingleton<CosmosCacheRepository>();
        services.AddSingleton<ICacheRepository>(provider => provider.GetRequiredService<CosmosCacheRepository>());
        services.AddSingleton<CosmosColdRepository>();
        services.AddSingleton<IColdRepository>(provider => provider.GetRequiredService<CosmosColdRepository>());

        services.AddSingleton<CacheService>();
        services.AddSingleton<EmailService>();
        services.AddSingleton<SD.API.Services.EventService>();
        services.AddSingleton<JobService>();
        services.AddSingleton<LoginService>();
        services.AddSingleton<MyProvidersService>();
        services.AddSingleton<PaymentService>();
        services.AddSingleton<UserService>();
        services.AddSingleton<WatchingService>();
        services.AddSingleton<WebhookService>();
        services.AddSingleton<WishListService>();

        services.AddDistributedMemoryCache();
    }
    catch (Exception ex)
    {
        SentrySdk.CaptureException(ex);

        throw;
    }
}

//https://github.com/App-vNext/Polly/wiki/Polly-and-HttpClientFactory
static IAsyncPolicy<HttpResponseMessage> GetRetryPolicy()
{
    return HttpPolicyExtensions
        .HandleTransientHttpError() // 408,5xx
        .WaitAndRetryAsync([TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2)]);
}