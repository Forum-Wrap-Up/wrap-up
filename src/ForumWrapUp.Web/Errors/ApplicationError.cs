using FluentResults;

namespace ForumWrapUp.Web.Errors;

public sealed class ApplicationError : Error
{
    public ApplicationError(ApplicationErrorCode code, string message, string? field = null) : base(message)
    {
        Code = code;
        Field = field;
    }

    public ApplicationErrorCode Code { get; }

    public string? Field { get; }
}
