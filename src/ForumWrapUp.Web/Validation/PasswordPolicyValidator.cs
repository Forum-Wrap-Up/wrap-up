using FluentResults;
using ForumWrapUp.Web.Errors;

namespace ForumWrapUp.Web.Validation;

public static class PasswordPolicyValidator
{
    public const int MinimumLength = 12;

    public static Result Validate(string? password)
    {
        if (string.IsNullOrWhiteSpace(password) || password.Length < MinimumLength)
            return Result.Fail(new ApplicationError(ApplicationErrorCode.Validation, $"Password must be at least {MinimumLength} characters.", "Password"));

        return Result.Ok();
    }
}
