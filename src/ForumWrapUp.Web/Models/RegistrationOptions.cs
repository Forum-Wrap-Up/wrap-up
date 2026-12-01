namespace ForumWrapUp.Web.Models;

public sealed class RegistrationOptions
{
    public TimeSpan Retention { get; set; } = TimeSpan.FromDays(7);
}
