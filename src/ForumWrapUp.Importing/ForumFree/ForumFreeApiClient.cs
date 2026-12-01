using FluentResults;
using ForumFree.Net;
using ForumFree.Net.Models;

namespace ForumWrapUp.Importing.ForumFree;

public sealed class ForumFreeApiClient : IForumFreeApiClient
{
    public const string ClientName = "ForumFree";
    private readonly ForumFreeClient _client;

    public ForumFreeApiClient(ForumFreeClient client)
    {
        _client = client;
    }

    public Task<Result<ProfileResponse>> GetProfileByIdAsync(int userId, CancellationToken cancellationToken = default)
    {
        if (userId <= 0)
            return Task.FromResult(Result.Fail<ProfileResponse>(new ImportError(ImportErrorCode.Validation, "MID must be positive.")));

        return ForumApiRequest.ExecuteAsync(() => _client.GetProfileByIdAsync(userId).WaitAsync(cancellationToken), cancellationToken);
    }

    public Task<Result<UserPostsResponse>> GetPostsByUserIdAsync(int userId, int page, CancellationToken cancellationToken = default)
    {
        if (userId <= 0 || page <= 0)
            return Task.FromResult(Result.Fail<UserPostsResponse>(new ImportError(ImportErrorCode.Validation, "MID and page must be positive.")));

        return ForumApiRequest.ExecuteAsync(() => _client.GetPostsByUserIdAsync(userId, page).WaitAsync(cancellationToken), cancellationToken);
    }
}
