using System.Net;
using System.Text.RegularExpressions;
using ForumWrapUp.Data;
using ForumWrapUp.Data.Entities;
using ForumWrapUp.Importing;
using ForumWrapUp.Importing.ForumFree;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace ForumWrapUp.Web.Tests;

public sealed class RegistrationTests
{
    [Fact]
    public async Task LegacyRegistrationUrlPermanentlyRedirectsToItalianRoute()
    {
        await using var application = new LoginWebApplicationFactory();
        await using WebApplicationFactory<Program> configured = Configure(application, new TestForumGuidVerifier());
        using HttpClient client = Client(configured);

        using HttpResponseMessage response = await client.GetAsync("/Account/Register");

        Assert.Equal(HttpStatusCode.MovedPermanently, response.StatusCode);
        Assert.Equal("/registrati", response.Headers.Location!.ToString());
    }

    [Fact]
    public async Task RegistrationResumesAndCreatesAnAccountOnlyAfterVerification()
    {
        await using var application = new LoginWebApplicationFactory();
        var verifier = new TestForumGuidVerifier { Result = false };
        await using WebApplicationFactory<Program> configured = Configure(application, verifier);
        using HttpClient client = Client(configured);

        string start = await client.GetStringAsync("/registrati");
        Assert.Contains("Passaggio 1 di 3", start);
        using HttpResponseMessage started = await PostAsync(client, "/registrati/Start", start, new() { ["Mid"] = "123" });
        Assert.Equal(HttpStatusCode.Redirect, started.StatusCode);
        string cookie = Assert.Single(started.Headers.GetValues("Set-Cookie"), value => value.StartsWith("NillWrapUp.Registration="));
        Assert.Contains("httponly", cookie);
        Assert.Contains("secure", cookie);
        Assert.Contains("samesite=strict", cookie);

        string pending = await client.GetStringAsync("/registrati");
        Assert.Contains("Passaggio 2 di 3", pending);
        Assert.Contains("MID <strong>123</strong>", pending);
        AssertLocalExpiry(pending);
        using HttpResponseMessage premature = await PostAsync(client, "/registrati/Complete", pending, new() { ["Password"] = "a long enough password", ["ConfirmPassword"] = "a long enough password" });
        Assert.Equal(HttpStatusCode.Redirect, premature.StatusCode);

        using HttpResponseMessage failed = await PostAsync(client, "/registrati/Verify", pending, new());
        Assert.Contains("Non abbiamo trovato il codice", WebUtility.HtmlDecode(await failed.Content.ReadAsStringAsync()));
        Assert.Equal(123, verifier.Mid);
        Assert.NotEqual(Guid.Empty, verifier.Code);

        verifier.Result = true;
        using HttpResponseMessage verified = await PostAsync(client, "/registrati/Verify", pending, new());
        Assert.Equal(HttpStatusCode.Redirect, verified.StatusCode);
        string passwordPage = await client.GetStringAsync("/registrati");
        Assert.Contains("Passaggio 3 di 3", passwordPage);
        Assert.Contains("verificato", passwordPage);
        Assert.Contains("<input id=\"registration-username\" name=\"username\" type=\"text\" value=\"123\" autocomplete=\"username\" readonly", passwordPage);
        Assert.Contains("id=\"registration-password\" autocomplete=\"new-password\"", passwordPage);
        Assert.Contains("id=\"registration-confirm\" autocomplete=\"new-password\"", passwordPage);
        AssertLocalExpiry(passwordPage);

        using HttpResponseMessage mismatch = await PostAsync(client, "/registrati/Complete", passwordPage, new() { ["username"] = "999", ["Password"] = "a long enough password", ["ConfirmPassword"] = "different password" });
        string mismatchHtml = WebUtility.HtmlDecode(await mismatch.Content.ReadAsStringAsync());
        Assert.Contains("Le password non coincidono", mismatchHtml);
        Assert.Contains("id=\"registration-username\" name=\"username\" type=\"text\" value=\"123\"", mismatchHtml);
        Assert.DoesNotContain("a long enough password", mismatchHtml);

        const string password = "a long enough password";
        using HttpResponseMessage completed = await PostAsync(client, "/registrati/Complete", passwordPage, new() { ["username"] = "999", ["Password"] = password, ["ConfirmPassword"] = password });
        Assert.Equal(HttpStatusCode.Redirect, completed.StatusCode);
        Assert.Equal("/riepilogo-annuale", completed.Headers.Location!.ToString());
        using HttpResponseMessage wrapUp = await client.GetAsync("/riepilogo-annuale");
        Assert.Equal(HttpStatusCode.OK, wrapUp.StatusCode);

        using IServiceScope scope = configured.Services.CreateScope();
        ForumWrapUpDbContext database = scope.ServiceProvider.GetRequiredService<ForumWrapUpDbContext>();
        UserAccount? account = await database.UserAccounts.FindAsync(123);
        Assert.NotNull(account);
        Assert.NotEqual(password, account.PasswordHash);
        Assert.Empty(database.RegistrationAttempts);
    }

    [Fact]
    public async Task ExpiredAttemptCannotResumeOrComplete()
    {
        await using var application = new LoginWebApplicationFactory();
        var verifier = new TestForumGuidVerifier { Result = true };
        await using WebApplicationFactory<Program> configured = Configure(application, verifier);
        using HttpClient client = Client(configured);
        string start = await client.GetStringAsync("/registrati");
        using HttpResponseMessage started = await PostAsync(client, "/registrati/Start", start, new() { ["Mid"] = "123" });
        string pending = await client.GetStringAsync("/registrati");
        using HttpResponseMessage verified = await PostAsync(client, "/registrati/Verify", pending, new());
        string passwordPage = await client.GetStringAsync("/registrati");

        using (IServiceScope scope = configured.Services.CreateScope())
        {
            ForumWrapUpDbContext database = scope.ServiceProvider.GetRequiredService<ForumWrapUpDbContext>();
            RegistrationAttempt attempt = Assert.Single(database.RegistrationAttempts);
            attempt.ExpiresAtUtc = DateTime.UtcNow.AddSeconds(-1);
            await database.SaveChangesAsync();
        }

        using HttpResponseMessage completed = await PostAsync(client, "/registrati/Complete", passwordPage, new() { ["Password"] = "a long enough password", ["ConfirmPassword"] = "a long enough password" });
        Assert.Contains("scaduta", WebUtility.HtmlDecode(await completed.Content.ReadAsStringAsync()));
        using IServiceScope verificationScope = configured.Services.CreateScope();
        ForumWrapUpDbContext verificationDatabase = verificationScope.ServiceProvider.GetRequiredService<ForumWrapUpDbContext>();
        Assert.Empty(verificationDatabase.UserAccounts);
    }

    [Fact]
    public async Task ForumFailureDoesNotVerifyAndAnotherBrowserCannotResume()
    {
        await using var application = new LoginWebApplicationFactory();
        var verifier = new TestForumGuidVerifier { Fail = true };
        await using WebApplicationFactory<Program> configured = Configure(application, verifier);
        using HttpClient client = Client(configured);
        string start = await client.GetStringAsync("/registrati");
        using HttpResponseMessage started = await PostAsync(client, "/registrati/Start", start, new() { ["Mid"] = "123" });
        string pending = await client.GetStringAsync("/registrati");
        using HttpResponseMessage failed = await PostAsync(client, "/registrati/Verify", pending, new());
        Assert.Contains("Non riusciamo a verificare", WebUtility.HtmlDecode(await failed.Content.ReadAsStringAsync()));
        using HttpClient otherBrowser = Client(configured);
        Assert.Contains("Passaggio 1 di 3", await otherBrowser.GetStringAsync("/registrati"));

        using IServiceScope scope = configured.Services.CreateScope();
        ForumWrapUpDbContext database = scope.ServiceProvider.GetRequiredService<ForumWrapUpDbContext>();
        Assert.Null(Assert.Single(database.RegistrationAttempts).ProfileVerifiedAtUtc);
    }

    [Fact]
    public async Task StartingAgainForTheSameMidInvalidatesThePreviousVerifiedAttempt()
    {
        await using var application = new LoginWebApplicationFactory();
        var verifier = new TestForumGuidVerifier { Result = true };
        await using WebApplicationFactory<Program> configured = Configure(application, verifier);
        using HttpClient first = Client(configured);
        string start = await first.GetStringAsync("/registrati");
        using HttpResponseMessage started = await PostAsync(first, "/registrati/Start", start, new() { ["Mid"] = "123" });
        string pending = await first.GetStringAsync("/registrati");
        using HttpResponseMessage verified = await PostAsync(first, "/registrati/Verify", pending, new());
        string passwordPage = await first.GetStringAsync("/registrati");

        using HttpClient second = Client(configured);
        string otherStart = await second.GetStringAsync("/registrati");
        using HttpResponseMessage restarted = await PostAsync(second, "/registrati/Start", otherStart, new() { ["Mid"] = "123" });
        using HttpResponseMessage oldCompletion = await PostAsync(first, "/registrati/Complete", passwordPage, new() { ["Password"] = "a long enough password", ["ConfirmPassword"] = "a long enough password" });
        Assert.Contains("non è disponibile", WebUtility.HtmlDecode(await oldCompletion.Content.ReadAsStringAsync()));
        Assert.Contains("Passaggio 2 di 3", await second.GetStringAsync("/registrati"));

        using IServiceScope scope = configured.Services.CreateScope();
        ForumWrapUpDbContext database = scope.ServiceProvider.GetRequiredService<ForumWrapUpDbContext>();
        Assert.Null(Assert.Single(database.RegistrationAttempts).ProfileVerifiedAtUtc);
        Assert.Empty(database.UserAccounts);
    }

    [Fact]
    public async Task RetentionCanBeConfigured()
    {
        await using var application = new LoginWebApplicationFactory();
        await using WebApplicationFactory<Program> withProfile = Configure(application, new TestForumGuidVerifier());
        await using WebApplicationFactory<Program> configured = withProfile.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["Registration:Retention"] = "02:00:00" })));
        using HttpClient client = Client(configured);
        string start = await client.GetStringAsync("/registrati");
        using HttpResponseMessage started = await PostAsync(client, "/registrati/Start", start, new() { ["Mid"] = "123" });
        Assert.Equal(HttpStatusCode.Redirect, started.StatusCode);

        using IServiceScope scope = configured.Services.CreateScope();
        ForumWrapUpDbContext database = scope.ServiceProvider.GetRequiredService<ForumWrapUpDbContext>();
        RegistrationAttempt attempt = Assert.Single(database.RegistrationAttempts);
        Assert.Equal(TimeSpan.FromHours(2), attempt.ExpiresAtUtc - attempt.CreatedAtUtc);
    }

    [Fact]
    public async Task MissingMidShowsFieldErrorWithoutCreatingAttempt()
    {
        await using var application = new LoginWebApplicationFactory();
        var profileApi = new TestForumProfileApiClient
        {
            Error = new ImportError(ImportErrorCode.ProfileNotFound, "The forum profile does not exist.")
        };
        await using WebApplicationFactory<Program> configured = Configure(application, new TestForumGuidVerifier(), profileApi);
        using HttpClient client = Client(configured);
        string start = await client.GetStringAsync("/registrati");

        using HttpResponseMessage response = await PostAsync(client, "/registrati/Start", start, new() { ["Mid"] = "123" });
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Non abbiamo trovato un profilo con questo MID", html);
        Assert.Contains("value=\"123\"", html);
        Assert.Equal(123, profileApi.RequestedMid);
        Assert.False(response.Headers.TryGetValues("Set-Cookie", out IEnumerable<string>? cookies) && cookies.Any(cookie => cookie.StartsWith("NillWrapUp.Registration=")));

        using IServiceScope scope = configured.Services.CreateScope();
        ForumWrapUpDbContext database = scope.ServiceProvider.GetRequiredService<ForumWrapUpDbContext>();
        Assert.Empty(database.RegistrationAttempts);
    }

    [Fact]
    public async Task WrapperPropagatesTheForum404ToTheRegistrationForm()
    {
        string? query = null;
        using IHost forum = await new HostBuilder()
            .ConfigureWebHost(webHost => webHost.UseTestServer()
                .Configure(application => application.Run(context =>
                {
                    query = context.Request.QueryString.Value;
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return Task.CompletedTask;
                })))
            .StartAsync();
        await using var application = new LoginWebApplicationFactory();
        await using WebApplicationFactory<Program> configured = application.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ForumApi:ForumUri"] = "https://forum.invalid/",
                    ["ForumApi:Cookie"] = "test-cookie"
                }));
            builder.ConfigureTestServices(services =>
                services.AddHttpClient(ForumFreeApiClient.ClientName)
                    .ConfigurePrimaryHttpMessageHandler(() => forum.GetTestServer().CreateHandler()));
        });
        using HttpClient client = Client(configured);
        string start = await client.GetStringAsync("/registrati");

        using HttpResponseMessage response = await PostAsync(client, "/registrati/Start", start, new() { ["Mid"] = "123" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Non abbiamo trovato un profilo", WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()));
        Assert.Contains("mid=123", query);
        Assert.Contains("cookie=1", query);
    }

    [Theory]
    [InlineData("server")]
    [InlineData("network")]
    [InlineData("timeout")]
    [InlineData("json")]
    [InlineData("mismatch")]
    public async Task ForumLookupFailuresDoNotInvalidateExistingAttempt(string failure)
    {
        await using var application = new LoginWebApplicationFactory();
        var profileApi = new TestForumProfileApiClient();
        await using WebApplicationFactory<Program> configured = Configure(application, new TestForumGuidVerifier(), profileApi);
        using HttpClient first = Client(configured);
        string start = await first.GetStringAsync("/registrati");
        using HttpResponseMessage started = await PostAsync(first, "/registrati/Start", start, new() { ["Mid"] = "123" });
        Assert.Equal(HttpStatusCode.Redirect, started.StatusCode);
        string original = await first.GetStringAsync("/registrati");
        Match originalCode = Regex.Match(original, "<textarea[^>]*id=\"verification-code\"[^>]*>([^<]+)</textarea>");
        Assert.True(originalCode.Success);

        profileApi.Error = failure switch
        {
            "server" or "network" or "timeout" => new ImportError(ImportErrorCode.Unavailable, "The forum is unavailable."),
            "json" => new ImportError(ImportErrorCode.InvalidResponse, "The forum returned an invalid response."),
            _ => null
        };
        profileApi.ReturnWrongMid = failure == "mismatch";
        using HttpClient second = Client(configured);
        string otherStart = await second.GetStringAsync("/registrati");
        using HttpResponseMessage response = await PostAsync(second, "/registrati/Start", otherStart, new() { ["Mid"] = "123" });
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Contains("Non riusciamo a controllare il MID", html);
        Assert.DoesNotContain("Non abbiamo trovato un profilo", html);
        string resumed = await first.GetStringAsync("/registrati");
        Assert.Contains(originalCode.Groups[1].Value, resumed);

        using IServiceScope scope = configured.Services.CreateScope();
        ForumWrapUpDbContext database = scope.ServiceProvider.GetRequiredService<ForumWrapUpDbContext>();
        Assert.Single(database.RegistrationAttempts);
    }

    private static void AssertLocalExpiry(string html)
    {
        Match expiry = Regex.Match(html, "<time datetime=\"([^\"]+)\" data-local-time></time>");
        Assert.True(expiry.Success);
        Assert.EndsWith("Z", expiry.Groups[1].Value);
        Assert.Contains("data-local-time-container hidden", html);
        Assert.Contains("/js/local-time.js?v=", html);
        Assert.DoesNotContain(" UTC", html);
    }

    private static WebApplicationFactory<Program> Configure(LoginWebApplicationFactory application, TestForumGuidVerifier verifier, TestForumProfileApiClient? profileApi = null)
    {
        return application.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IForumGuidVerificationService>();
            services.AddSingleton<IForumGuidVerificationService>(verifier);
            services.RemoveAll<IForumFreeApiClient>();
            services.AddSingleton<IForumFreeApiClient>(profileApi ?? new TestForumProfileApiClient());
        }));
    }

    private static HttpClient Client(WebApplicationFactory<Program> application)
    {
        return application.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string path, string html, Dictionary<string, string> fields)
    {
        Match token = Regex.Match(html, "name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"");
        Assert.True(token.Success);
        fields["__RequestVerificationToken"] = WebUtility.HtmlDecode(token.Groups[1].Value);
        using var content = new FormUrlEncodedContent(fields);
        return await client.PostAsync(path, content);
    }
}
