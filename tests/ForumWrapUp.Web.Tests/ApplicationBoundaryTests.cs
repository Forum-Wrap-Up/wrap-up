using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentResults;
using ForumWrapUp.Data;
using ForumWrapUp.Data.Entities;
using ForumWrapUp.Importing;
using ForumWrapUp.Importing.ForumFree;
using ForumWrapUp.Web.Errors;
using ForumWrapUp.Web.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ForumWrapUp.Web.Tests;

public sealed class ApplicationBoundaryTests
{
    private const string AdminToken = "application-boundary-test-token";

    [Fact]
    public async Task AdminUserOperationsPreserveSuccessConflictAndNotFoundResponses()
    {
        await using var application = new LoginWebApplicationFactory();
        await using WebApplicationFactory<Program> configured = Configure(application, new TestForumProfileApiClient());
        using HttpClient client = AdminClient(configured);
        var credentials = new { mid = 123, password = LoginWebApplicationFactory.Password };

        using HttpResponseMessage created = await client.PostAsJsonAsync("/api/admin/users", credentials);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.EndsWith("/api/admin/users/123", created.Headers.Location!.ToString());
        using HttpResponseMessage duplicate = await client.PostAsJsonAsync("/api/admin/users", credentials);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        using HttpResponseMessage password = await client.PutAsJsonAsync("/api/admin/users/123/password", new { password = "another valid passphrase" });
        Assert.Equal(HttpStatusCode.NoContent, password.StatusCode);
        using HttpResponseMessage missing = await client.PutAsJsonAsync("/api/admin/users/999/password", new { password = "another valid passphrase" });
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        using HttpResponseMessage invalid = await client.PutAsJsonAsync("/api/admin/users/123/password", new { password = "            " });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    [Fact]
    public async Task ImportControllerMapsValidationAndMissingAccountsWithoutExceptions()
    {
        await using var application = new LoginWebApplicationFactory();
        await application.SeedAccountsAsync();
        await using WebApplicationFactory<Program> configured = Configure(application, new TestForumProfileApiClient());
        using HttpClient client = AdminClient(configured);

        using HttpResponseMessage invalid = await client.PostAsJsonAsync("/api/admin/imports", new { mid = 123, fromDate = "2026-02-01", toDate = "2026-01-01" });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Contains("start date must not be after", await invalid.Content.ReadAsStringAsync());
        using HttpResponseMessage missing = await client.PostAsJsonAsync("/api/admin/imports", new { mid = 999, fromDate = "2026-01-01", toDate = "2026-02-01" });
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        using HttpResponseMessage inactive = await client.PostAsJsonAsync("/api/admin/imports", new { mid = 456, fromDate = "2026-01-01", toDate = "2026-02-01" });
        Assert.Equal(HttpStatusCode.NotFound, inactive.StatusCode);
        using HttpResponseMessage queued = await client.PostAsJsonAsync("/api/admin/imports", new { mid = 123, fromDate = "2026-01-01", toDate = "2026-02-01" });
        Assert.Equal(HttpStatusCode.Accepted, queued.StatusCode);
        using HttpResponseMessage status = await client.GetAsync(queued.Headers.Location);
        Assert.Equal(HttpStatusCode.OK, status.StatusCode);
    }

    [Theory]
    [InlineData("missing", "Unable to retrieve")]
    [InlineData("network", "Unable to retrieve")]
    [InlineData("timeout", "Unable to retrieve")]
    [InlineData("json", "invalid profile response")]
    [InlineData("mismatch", "invalid profile response")]
    [InlineData("duplicate", "invalid profile response")]
    public async Task AdminProfileControllerOnlyReceivesApplicationFailures(string failure, string expectedMessage)
    {
        var profileApi = new TestForumProfileApiClient
        {
            ReturnWrongMid = failure == "mismatch",
            ReturnDuplicateMid = failure == "duplicate",
            Error = failure switch
            {
                "missing" => new ImportError(ImportErrorCode.ProfileNotFound, "The forum profile does not exist."),
                "network" or "timeout" => new ImportError(ImportErrorCode.Unavailable, "The forum is unavailable."),
                "json" => new ImportError(ImportErrorCode.InvalidResponse, "The forum returned an invalid response."),
                _ => null
            }
        };
        await using var application = new LoginWebApplicationFactory();
        await using WebApplicationFactory<Program> configured = Configure(application, profileApi);
        using HttpClient client = AdminClient(configured);

        using HttpResponseMessage response = await client.PostAsync("/api/admin/forum-profiles/123/refresh", null);
        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        string body = await response.Content.ReadAsStringAsync();
        Assert.Contains(expectedMessage, body);
        Assert.DoesNotContain("private upstream error", body);
    }

    [Fact]
    public async Task RefreshPersistsAValidProfileAndDoesNotMisclassifyDatabaseFailuresAsForumFailures()
    {
        await using var application = new LoginWebApplicationFactory();
        await using WebApplicationFactory<Program> configured = Configure(application, new TestForumProfileApiClient());
        using HttpClient client = AdminClient(configured);
        using HttpResponseMessage refreshed = await client.PostAsync("/api/admin/forum-profiles/123/refresh", null);
        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        Assert.Contains("Nill Member", await refreshed.Content.ReadAsStringAsync());

        await using WebApplicationFactory<Program> failing = configured.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.ConfigureDbContext<ForumWrapUpDbContext>(options => options.AddInterceptors(new FailingSaveChangesInterceptor()))));
        using HttpClient failingClient = AdminClient(failing);
        using HttpResponseMessage response = await failingClient.PostAsync("/api/admin/forum-profiles/123/refresh", null);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        string body = await response.Content.ReadAsStringAsync();
        Assert.Contains("Unable to save", body);
        Assert.DoesNotContain("Synthetic database failure", body);
    }

    [Fact]
    public async Task RequestCancellationAndUnexpectedIntegrationExceptionsAreNotConvertedToExpectedFailures()
    {
        var profileApi = new TestForumProfileApiClient();
        await using var application = new LoginWebApplicationFactory();
        await using WebApplicationFactory<Program> configured = Configure(application, profileApi);
        using IServiceScope scope = configured.Services.CreateScope();
        ForumProfileApplicationService profiles = scope.ServiceProvider.GetRequiredService<ForumProfileApplicationService>();
        using var cancellation = new CancellationTokenSource();
        profileApi.OnGetProfile = cancellation.Cancel;
        profileApi.Failure = new TaskCanceledException();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => profiles.FindAsync(123, cancellation.Token));

        profileApi.OnGetProfile = null;
        profileApi.Failure = new InvalidOperationException("Unexpected programming error");
        await Assert.ThrowsAsync<InvalidOperationException>(() => profiles.FindAsync(123, CancellationToken.None));
    }

    [Fact]
    public async Task RegistrationOwnsPasswordPolicyAndProfileVerificationRules()
    {
        await using var application = new LoginWebApplicationFactory();
        await using WebApplicationFactory<Program> configured = Configure(application, new TestForumProfileApiClient());
        using IServiceScope scope = configured.Services.CreateScope();
        RegistrationService registrations = scope.ServiceProvider.GetRequiredService<RegistrationService>();
        Result<RegistrationAttempt> started = await registrations.StartAsync(123, CancellationToken.None);
        Assert.True(started.IsSuccess);
        Result<UserAccount> unverified = await registrations.CompleteAsync(started.Value, LoginWebApplicationFactory.Password, LoginWebApplicationFactory.Password, CancellationToken.None);
        Assert.True(unverified.HasError<ApplicationError>(error => error.Code == ApplicationErrorCode.NotVerified));

        started.Value.ProfileVerifiedAtUtc = DateTime.UtcNow;
        Result<UserAccount> invalid = await registrations.CompleteAsync(started.Value, "short", "different", CancellationToken.None);
        Assert.True(invalid.IsFailed);
        Assert.Contains(invalid.Errors.OfType<ApplicationError>(), error => error.Field == "Password");
        Assert.Contains(invalid.Errors.OfType<ApplicationError>(), error => error.Field == "ConfirmPassword");
        ForumWrapUpDbContext database = scope.ServiceProvider.GetRequiredService<ForumWrapUpDbContext>();
        Assert.Empty(database.UserAccounts);
    }

    private static WebApplicationFactory<Program> Configure(LoginWebApplicationFactory application, TestForumProfileApiClient profiles)
    {
        return application.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["AdminApi:Token"] = AdminToken }));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IForumFreeApiClient>();
                services.AddSingleton<IForumFreeApiClient>(profiles);
                services.RemoveAll<IForumGuidVerificationService>();
                services.AddSingleton<IForumGuidVerificationService, TestForumGuidVerifier>();
            });
        });
    }

    private static HttpClient AdminClient(WebApplicationFactory<Program> application)
    {
        HttpClient client = application.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", AdminToken);
        return client;
    }
}
