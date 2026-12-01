using FluentResults;
using ForumFree.Net.Models;

namespace ForumWrapUp.Importing.ForumFree;

public interface IForumFreeApiClient
{
    Task<Result<ProfileResponse>> GetProfileByIdAsync(int userId, CancellationToken cancellationToken = default);

    Task<Result<UserPostsResponse>> GetPostsByUserIdAsync(int userId, int page, CancellationToken cancellationToken = default);
}
