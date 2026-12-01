using ForumFree.Net;
using ForumWrapUp.Importing.ForumFree;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ForumWrapUp.Importing;

public static class ForumImportServiceCollectionExtensions
{
    public static IServiceCollection AddForumWrapUpImporting(this IServiceCollection services, IConfiguration configuration, bool validateOnStart = false)
    {
        OptionsBuilder<ForumImportApiOptions> apiOptions = services.AddOptions<ForumImportApiOptions>()
            .Bind(configuration.GetSection(ForumImportApiOptions.SectionName))
            .Validate(options => options.ForumUri is { IsAbsoluteUri: true } && options.ForumUri.Scheme == Uri.UriSchemeHttps, "ForumApi:ForumUri must be an absolute HTTPS URI.")
            .Validate(options => options.MaximumPageDelay >= TimeSpan.Zero, "ForumApi:MaximumPageDelay cannot be negative.");
        OptionsBuilder<ForumImportWorkerOptions> workerOptions = services.AddOptions<ForumImportWorkerOptions>()
            .Bind(configuration.GetSection(ForumImportWorkerOptions.SectionName))
            .Validate(options => options.QueueCheckInterval > TimeSpan.Zero, "ForumImport:QueueCheckInterval must be positive.");

        if (validateOnStart)
        {
            apiOptions.ValidateOnStart();
            workerOptions.ValidateOnStart();
        }

        services.AddTransient<ForumFreeCookieHandler>();
        services.AddHttpClient<ForumFreeClient>(ForumFreeApiClient.ClientName, ConfigureForumApiClient)
            .AddHttpMessageHandler<ForumFreeCookieHandler>()
            .AddTypedClient<IForumGuidVerificationService, ForumGuidVerificationService>();

        services.AddScoped<IForumFreeApiClient, ForumFreeApiClient>();
        services.AddScoped<ForumImportOperationManager>();
        services.AddScoped<ForumImportProcessor>();
        services.AddScoped<ForumProfileService>();
        services.AddScoped<ForumProfileImporter>();
        services.AddScoped<ForumPostPageImporter>();
        services.AddScoped<ForumRawReferenceSynchronizer>();
        services.AddScoped<ForumRawPostSynchronizer>();
        services.AddScoped<ForumRawDataSynchronizer>();
        services.AddScoped<IForumDataImportService, ForumDataImportService>();

        return services;
    }

    private static void ConfigureForumApiClient(IServiceProvider serviceProvider, HttpClient client)
    {
        ForumImportApiOptions options = serviceProvider.GetRequiredService<IOptions<ForumImportApiOptions>>().Value;

        client.BaseAddress = options.ForumUri;
    }
}
