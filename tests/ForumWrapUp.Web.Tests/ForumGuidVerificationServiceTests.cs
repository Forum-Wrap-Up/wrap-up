using System.Net;
using System.Net.Http.Headers;
using System.Text;
using FluentResults;
using ForumWrapUp.Importing.ForumFree;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ForumWrapUp.Web.Tests;

public sealed class ForumGuidVerificationServiceTests
{
    [Theory]
    [InlineData("Windows-1252")]
    [InlineData("\"Windows-1252\"")]
    public async Task VerifyAsync_WhenProfileUsesWindows1252_ReturnsTrue(string charset)
    {
        string guidText = "e1b45d6c-7b45-4d11-aa52-b0a1cf2d6845";
        string html = $"<dl class=\"profile-contacts\"><dt>Contatto: caff\u00e8</dt><dd>{guidText}</dd></dl>";
        byte[] body = Encoding.Latin1.GetBytes(html);
        using var handler = new TestHttpMessageHandler((_, _) =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(body)
            };
            response.Content.Headers.ContentType = new MediaTypeHeaderValue("text/html")
            {
                CharSet = charset
            };
            return Task.FromResult(response);
        });
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://forum.invalid/") };
        var service = new ForumGuidVerificationService(client);
        Guid guid = Guid.Parse(guidText);

        Result<bool> isVerified = await service.VerifyAsync(7831486, guid);

        Assert.True(isVerified.IsSuccess);
        Assert.True(isVerified.Value);
    }

    [Fact]
    public async Task VerifyAsync_WhenGuidIsInProfileContacts_ReturnsTrueAndRequestsContactTab()
    {
        string? requestPathAndQuery = null;
        string? requestCookie = null;
        string guidText = "e1b45d6c-7b45-4d11-aa52-b0a1cf2d6845";
        string html = $"""
            <dl class="profile-contacts">
                <dt class="Sub Item">Other contacts</dt>
                <dd class="mini_buttons Sub Item">{guidText}</dd>
            </dl>
            """;

        using IHost host = await new HostBuilder()
            .ConfigureWebHost(webHost => webHost.UseTestServer()
                .Configure(application => application.Run(async context =>
                {
                    requestPathAndQuery = $"{context.Request.Path}{context.Request.QueryString}";
                    requestCookie = context.Request.Headers.Cookie.ToString();
                    context.Response.ContentType = "text/html";
                    await context.Response.WriteAsync(html);
                })))
            .StartAsync();

        using var factory = new LoginWebApplicationFactory();
        using var configured = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ForumApi:ForumUri"] = "https://forum.invalid/",
                    ["ForumApi:Cookie"] = "test-cookie"
                }));
            builder.ConfigureTestServices(services =>
                services.AddHttpClient(ForumFreeApiClient.ClientName)
                    .ConfigurePrimaryHttpMessageHandler(() => host.GetTestServer().CreateHandler()));
        });
        using IServiceScope scope = configured.Services.CreateScope();
        IForumGuidVerificationService service = scope.ServiceProvider.GetRequiredService<IForumGuidVerificationService>();
        Guid guid = Guid.Parse(guidText);

        Result<bool> isVerified = await service.VerifyAsync(7831486, guid);

        Assert.True(isVerified.IsSuccess);
        Assert.True(isVerified.Value);
        Assert.Equal("/?act=Profile&MID=7831486&tab=contact", requestPathAndQuery);
        Assert.Equal("test-cookie", requestCookie);

        Result<bool> repeated = await service.VerifyAsync(7831486, guid);
        Assert.True(repeated.IsSuccess);
        Assert.True(repeated.Value);
    }

    [Fact]
    public async Task VerifyAsync_WhenGuidIsOutsideProfileContacts_ReturnsFalse()
    {
        string guidText = "e1b45d6c-7b45-4d11-aa52-b0a1cf2d6845";
        string html = $"""
            <script>const profileGuid = "{guidText}";</script>
            <dl class="profile-contacts"><dd>another contact</dd></dl>
            """;

        using IHost host = await new HostBuilder()
            .ConfigureWebHost(webHost => webHost.UseTestServer()
                .Configure(application => application.Run(async context =>
                {
                    context.Response.ContentType = "text/html";
                    await context.Response.WriteAsync(html);
                })))
            .StartAsync();

        using HttpClient client = host.GetTestClient();
        ForumGuidVerificationService service = new(client);
        Guid guid = Guid.Parse(guidText);

        Result<bool> isVerified = await service.VerifyAsync(7831486, guid);

        Assert.True(isVerified.IsSuccess);
        Assert.False(isVerified.Value);
    }
}
