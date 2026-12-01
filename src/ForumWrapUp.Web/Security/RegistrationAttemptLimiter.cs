using System.Threading.RateLimiting;

namespace ForumWrapUp.Web.Security;

public sealed class RegistrationAttemptLimiter : IDisposable
{
    private readonly LoginAttemptLimiter _limiter = new();

    public RateLimitLease Acquire(HttpContext context)
    {
        return _limiter.Acquire(context);
    }

    public void Dispose()
    {
        _limiter.Dispose();
    }
}
