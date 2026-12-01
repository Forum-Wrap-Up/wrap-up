using FluentResults;
using ForumWrapUp.Importing;
using ForumWrapUp.Importing.ForumFree;

namespace ForumWrapUp.Web.Tests;

public sealed class TestForumGuidVerifier : IForumGuidVerificationService
{
    public bool Result { get; set; }
    public bool Fail { get; set; }
    public int Mid { get; private set; }
    public Guid Code { get; private set; }

    public Task<Result<bool>> VerifyAsync(int mid, Guid guid, CancellationToken cancellationToken = default)
    {
        Mid = mid;
        Code = guid;
        if (Fail)
            return Task.FromResult(FluentResults.Result.Fail<bool>(new ImportError(ImportErrorCode.Unavailable, "The forum is unavailable.")));
        return Task.FromResult(FluentResults.Result.Ok(Result));
    }
}
