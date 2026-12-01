using Microsoft.Extensions.Options;

namespace ForumWrapUp.Importing.ForumFree;

public sealed class ForumFreeCookieHandler : DelegatingHandler
{
    private readonly IForumApiCookieProvider _cookieProvider;

    public ForumFreeCookieHandler(IForumApiCookieProvider cookieProvider)
    {
        _cookieProvider = cookieProvider;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string cookie = await _cookieProvider.GetCookieAsync(cancellationToken);

        if (!ForumApiCookieOptions.IsValidCookie(cookie))
            throw new OptionsValidationException(Options.DefaultName, typeof(ForumApiCookieOptions), ["ForumApi:Cookie must be nonempty and contain no line breaks."]);

        if (!request.Headers.TryAddWithoutValidation("Cookie", cookie))
            throw new InvalidOperationException("The ForumFree API cookie could not be added to the request.");

        return await base.SendAsync(request, cancellationToken);
    }
}
