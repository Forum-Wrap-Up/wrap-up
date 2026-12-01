using System.Net;
using System.Text.Json;
using FluentResults;
using Microsoft.Extensions.Options;

namespace ForumWrapUp.Importing.ForumFree;

internal static class ForumApiRequest
{
    public static async Task<Result<T>> ExecuteAsync<T>(Func<Task<T>> request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            T value = await request();
            cancellationToken.ThrowIfCancellationRequested();
            return Result.Ok(value);
        }
        catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Result.Fail<T>(new ImportError(ImportErrorCode.ProfileNotFound, "The forum profile does not exist."));
        }
        catch (JsonException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Result.Fail<T>(new ImportError(ImportErrorCode.InvalidResponse, "The forum returned an invalid response."));
        }
        catch (Exception exception) when (exception is HttpRequestException or OptionsValidationException || exception is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Result.Fail<T>(new ImportError(ImportErrorCode.Unavailable, "The forum is unavailable."));
        }
    }
}
