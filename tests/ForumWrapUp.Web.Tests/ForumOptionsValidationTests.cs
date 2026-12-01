using FluentResults;
using ForumWrapUp.Importing;
using ForumWrapUp.Importing.ForumFree;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace ForumWrapUp.Web.Tests;

public sealed class ForumOptionsValidationTests
{
    [Theory]
    [InlineData("ForumApi:ForumUri", null)]
    [InlineData("ForumApi:ForumUri", "/relative")]
    [InlineData("ForumApi:ForumUri", "http://forum.invalid/")]
    [InlineData("ForumApi:MaximumPageDelay", "-00:00:01")]
    [InlineData("ForumImport:QueueCheckInterval", "00:00:00")]
    public async Task RequiredIntegration_InvalidOptions_FailsAtStartup(string key, string? value)
    {
        var settings = new Dictionary<string, string?> { ["ForumApi:ForumUri"] = "https://forum.invalid/" };
        settings[key] = value;
        HostApplicationBuilder builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Services.AddForumWrapUpImporting(builder.Configuration, validateOnStart: true);
        using IHost host = builder.Build();

        await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("private-cookie\r\ninvalid-header")]
    public void RequiredIntegration_InvalidCookie_FailsAtStartupWithoutLeakingCookie(string? cookie)
    {
        using var factory = new LoginWebApplicationFactory();
        using var configured = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:ForumWrapUp", "Host=unused;Database=unused;Username=unused;Password=unused");
            builder.UseSetting("ForumApi:ForumUri", "https://forum.invalid/");
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["ForumApi:Cookie"] = cookie }));
        });

        OptionsValidationException error = Assert.Throws<OptionsValidationException>(() => configured.CreateClient());

        Assert.Equal(typeof(ForumApiCookieOptions), error.OptionsType);
        Assert.DoesNotContain("private-cookie", error.Message);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OptionalIntegration_InvalidConfiguration_IsValidatedAtClientResolutionOrRequest(bool validUri)
    {
        using var factory = new LoginWebApplicationFactory();
        using var configured = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ForumApi:ForumUri"] = validUri ? "https://forum.invalid/" : null,
                    ["ForumApi:Cookie"] = null
                }));
            builder.ConfigureTestServices(services =>
                services.AddHttpClient(ForumFreeApiClient.ClientName).ConfigurePrimaryHttpMessageHandler(() =>
                    new TestHttpMessageHandler((_, _) => throw new InvalidOperationException("Must not send HTTP without valid configuration."))));
        });
        using IServiceScope scope = configured.Services.CreateScope();
        if (!validUri)
        {
            OptionsValidationException validation = Assert.Throws<OptionsValidationException>(() =>
                scope.ServiceProvider.GetRequiredService<IForumFreeApiClient>());
            Assert.Equal(typeof(ForumImportApiOptions), validation.OptionsType);
            return;
        }

        IForumFreeApiClient api = scope.ServiceProvider.GetRequiredService<IForumFreeApiClient>();

        IResultBase result = await api.GetProfileByIdAsync(123);

        Assert.True(result.IsFailed);
        ImportError error = Assert.IsType<ImportError>(Assert.Single(result.Errors));
        Assert.Equal(ImportErrorCode.Unavailable, error.Code);
    }
}
