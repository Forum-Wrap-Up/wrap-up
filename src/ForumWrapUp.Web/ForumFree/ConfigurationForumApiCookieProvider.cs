using ForumWrapUp.Importing.ForumFree;
using Microsoft.Extensions.Options;

namespace ForumWrapUp.Web.ForumFree;

public sealed class ConfigurationForumApiCookieProvider : IForumApiCookieProvider
{
    private readonly IOptions<ForumApiCookieOptions> _options;

    public ConfigurationForumApiCookieProvider(IOptions<ForumApiCookieOptions> options)
    {
        _options = options;
    }

    public ValueTask<string> GetCookieAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return ValueTask.FromResult(_options.Value.Cookie!);
    }
}
