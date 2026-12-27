using BlazorApp.Api.Repositories;
using BlazorApp.Api.Utils;
using BlazorApp.Shared;
using Microsoft.Azure.Cosmos;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Extensions.OpenApi.Extensions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var host = new HostBuilder()
    .ConfigureAppConfiguration(configuration =>
    {
        configuration.AddJsonFile("local.settings.json", optional: true, reloadOnChange: true);
        configuration.AddEnvironmentVariables();
    })
    .ConfigureFunctionsWebApplication(worker => worker.UseNewtonsoftJson())
    .ConfigureServices((context, services) =>
    {
        services.AddMvc().AddNewtonsoftJson();
        services.AddSingleton(new CosmosClient(context.Configuration["COSMOS_DB_CONNECTION_STRING"]));
        services.AddSingleton<CosmosDBRepository<TenantSettings>>();
        services.AddSingleton<CosmosDBRepository<UserContactInfo>>();
        services.AddSingleton<CosmosDBRepository<Route>>();
        services.AddSingleton<CosmosDBRepository<TagSet>>();
        services.AddSingleton<CosmosDBRepository<MeetingPlace>>();
        services.AddSingleton<CosmosDBRepository<RoutesSettings>>();
        services.AddSingleton<CosmosDBRepository<Article>>();
        services.AddSingleton<CosmosDBRepository<Comment>>();
        services.AddSingleton<ServerSettingsRepository>();
        services.AddSingleton<TenantSettingsRepository>();
        services.AddSingleton<LinkPreviewService>(_ => new LinkPreviewService(LinkPreviewService.CreateHttpClient()));
    })
    .Build();

host.Run();
