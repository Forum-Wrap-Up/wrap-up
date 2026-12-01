using FluentResults;
using ForumFree.Net.Models;
using ForumWrapUp.Importing;
using ForumWrapUp.Importing.ForumFree;

namespace ForumWrapUp.Web.Tests;

public sealed class TestForumProfileApiClient : IForumFreeApiClient
{
    public Exception? Failure { get; set; }
    public ImportError? Error { get; set; }
    public bool ReturnWrongMid { get; set; }
    public bool ReturnDuplicateMid { get; set; }
    public int? RequestedMid { get; private set; }
    public Action? OnGetProfile { get; set; }
    public Func<int, Result<UserPostsResponse>>? Posts { get; set; }
    public List<int> RequestedPages { get; } = [];

    public Task<Result<ProfileResponse>> GetProfileByIdAsync(int userId, CancellationToken cancellationToken = default)
    {
        RequestedMid = userId;
        OnGetProfile?.Invoke();
        cancellationToken.ThrowIfCancellationRequested();
        if (Failure is not null)
            throw Failure;
        if (Error is not null)
            return Task.FromResult(Result.Fail<ProfileResponse>(Error));

        int profileId = ReturnWrongMid ? userId + 1 : userId;
        ProfileResponse response = new()
        {
            IdForum = 1,
            Profiles = new Dictionary<string, UserProfile>
            {
                ["profile"] = new UserProfile { Id = profileId, Nickname = "Nill Member" }
            }
        };
        if (ReturnDuplicateMid)
            response.Profiles.Add("duplicate", new UserProfile { Id = profileId });

        return Task.FromResult(Result.Ok(response));
    }

    public Task<Result<UserPostsResponse>> GetPostsByUserIdAsync(int userId, int page, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        RequestedPages.Add(page);
        Result<UserPostsResponse> result = Posts?.Invoke(page) ?? throw new NotSupportedException();
        return Task.FromResult(result);
    }
}
