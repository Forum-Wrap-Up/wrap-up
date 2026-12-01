using FluentResults;
using ForumWrapUp.Importing;
using ForumWrapUp.Web.Errors;

namespace ForumWrapUp.Web.Services;

internal static class ImportResultMapping
{
    public static Result<T> ToApplicationResult<T>(this Result<T> result)
    {
        if (result.IsSuccess)
            return Result.Ok(result.Value);

        IEnumerable<IError> errors = result.Errors.Select(error =>
        {
            if (error is not ImportError importError)
                throw new InvalidOperationException("The import service returned an unknown error contract.");

            ApplicationErrorCode code = importError.Code switch
            {
                ImportErrorCode.Validation => ApplicationErrorCode.Validation,
                ImportErrorCode.NotFound => ApplicationErrorCode.NotFound,
                ImportErrorCode.ProfileNotFound => ApplicationErrorCode.ProfileNotFound,
                ImportErrorCode.Unavailable => ApplicationErrorCode.Unavailable,
                ImportErrorCode.InvalidResponse => ApplicationErrorCode.InvalidExternalResponse,
                _ => throw new InvalidOperationException("The import service returned an unknown error code.")
            };
            return (IError)new ApplicationError(code, importError.Message);
        });
        return Result.Fail<T>(errors);
    }
}
