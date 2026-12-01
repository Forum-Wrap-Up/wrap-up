namespace ForumWrapUp.Importing.ForumFree;

public sealed class ForumApiCookieOptions
{
    public string? Cookie { get; set; }

    public static bool IsValidCookie(string? cookie)
    {
        return !string.IsNullOrWhiteSpace(cookie) && !cookie.Contains('\r') && !cookie.Contains('\n');
    }
}
