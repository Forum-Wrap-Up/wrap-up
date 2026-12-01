using FluentResults;

namespace ForumWrapUp.Importing.ForumFree;

public interface IForumGuidVerificationService
{
    Task<Result<bool>> VerifyAsync(int mid, Guid guid, CancellationToken cancellationToken = default);
}
