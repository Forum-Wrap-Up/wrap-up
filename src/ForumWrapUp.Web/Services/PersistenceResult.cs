using System.Data.Common;
using FluentResults;
using ForumWrapUp.Web.Errors;
using Microsoft.EntityFrameworkCore;

namespace ForumWrapUp.Web.Services;

internal static class PersistenceResult
{
    public static async Task<Result<T>> ExecuteAsync<T>(Func<Task<Result<T>>> operation, ILogger logger, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            return await operation();
        }
        catch (Exception exception) when (exception is DbException or DbUpdateException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            logger.LogWarning("An application operation failed while accessing persistence ({ExceptionType}).", exception.GetType().Name);
            return Result.Fail<T>(new ApplicationError(ApplicationErrorCode.PersistenceFailure, "The operation could not be saved or retrieved."));
        }
    }
}
