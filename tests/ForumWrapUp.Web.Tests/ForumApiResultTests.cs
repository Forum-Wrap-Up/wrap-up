using System.Net;
using FluentResults;
using ForumFree.Net;
using ForumWrapUp.Importing;
using ForumWrapUp.Importing.ForumFree;

namespace ForumWrapUp.Web.Tests;

public sealed class ForumApiResultTests
{
    [Theory]
    [InlineData(false, "404", ImportErrorCode.ProfileNotFound)]
    [InlineData(true, "404", ImportErrorCode.ProfileNotFound)]
    [InlineData(false, "500", ImportErrorCode.Unavailable)]
    [InlineData(true, "500", ImportErrorCode.Unavailable)]
    [InlineData(false, "network", ImportErrorCode.Unavailable)]
    [InlineData(true, "network", ImportErrorCode.Unavailable)]
    [InlineData(false, "timeout", ImportErrorCode.Unavailable)]
    [InlineData(true, "timeout", ImportErrorCode.Unavailable)]
    [InlineData(false, "json", ImportErrorCode.InvalidResponse)]
    [InlineData(true, "json", ImportErrorCode.InvalidResponse)]
    public async Task ApiClient_ExpectedTransportFailures_ReturnImportErrors(bool posts, string failure, ImportErrorCode expected)
    {
        using HttpClient client = CreateClient((_, _) => failure switch
        {
            "404" => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)),
            "500" => Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)),
            "network" => throw new HttpRequestException("private upstream details"),
            "timeout" => throw new TaskCanceledException("private upstream details"),
            "json" => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{invalid json") }),
            _ => throw new InvalidOperationException()
        });
        var wrapper = new ForumFreeClient(client);
        var api = new ForumFreeApiClient(wrapper);

        IResultBase result = posts
            ? await api.GetPostsByUserIdAsync(123, 1)
            : await api.GetProfileByIdAsync(123);

        Assert.True(result.IsFailed);
        ImportError error = Assert.IsType<ImportError>(Assert.Single(result.Errors));
        Assert.Equal(expected, error.Code);
        Assert.DoesNotContain("private", error.Message);
        Assert.DoesNotContain("invalid json", error.Message);
    }

    [Fact]
    public async Task ApiClient_CallerCancellation_StopsWaitingWithoutCancellingInjectedClientRequest()
    {
        var started = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using HttpClient client = CreateClient(async (_, token) =>
        {
            started.SetResult(token);
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
                return new HttpResponseMessage(HttpStatusCode.OK);
            }
            finally
            {
                stopped.SetResult();
            }
        });
        var wrapper = new ForumFreeClient(client);
        var api = new ForumFreeApiClient(wrapper);
        using var cancellation = new CancellationTokenSource();

        Task request = api.GetProfileByIdAsync(123, cancellation.Token);
        CancellationToken transportToken = await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cancellation.Cancel();

        try
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request);
            Assert.False(transportToken.IsCancellationRequested);
        }
        finally
        {
            client.CancelPendingRequests();
            await stopped.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
    }

    [Fact]
    public async Task ApiClient_ProgrammingError_IsNotTranslated()
    {
        using HttpClient client = CreateClient((_, _) => throw new InvalidOperationException("unexpected bug"));
        var wrapper = new ForumFreeClient(client);
        var api = new ForumFreeApiClient(wrapper);

        await Assert.ThrowsAsync<InvalidOperationException>(() => api.GetProfileByIdAsync(123));
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, ImportErrorCode.ProfileNotFound)]
    [InlineData(HttpStatusCode.ServiceUnavailable, ImportErrorCode.Unavailable)]
    public async Task GuidVerification_TransportFailure_UsesSameImportContract(HttpStatusCode status, ImportErrorCode expected)
    {
        using HttpClient client = CreateClient((_, _) => Task.FromResult(new HttpResponseMessage(status)));
        var service = new ForumGuidVerificationService(client);

        Result<bool> result = await service.VerifyAsync(123, Guid.NewGuid());

        Assert.True(result.IsFailed);
        ImportError error = Assert.IsType<ImportError>(Assert.Single(result.Errors));
        Assert.Equal(expected, error.Code);
    }

    [Fact]
    public async Task GuidVerification_CallerCancellation_CancelsUnderlyingRequest()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using HttpClient client = CreateClient(async (_, token) =>
        {
            started.SetResult();
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
                return new HttpResponseMessage(HttpStatusCode.OK);
            }
            finally
            {
                stopped.SetResult();
            }
        });
        var service = new ForumGuidVerificationService(client);
        using var cancellation = new CancellationTokenSource();

        Task request = service.VerifyAsync(123, Guid.NewGuid(), cancellation.Token);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request);
        await stopped.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    private static HttpClient CreateClient(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
    {
        var handler = new TestHttpMessageHandler(send);
        return new HttpClient(handler) { BaseAddress = new Uri("https://forum.invalid/") };
    }
}
