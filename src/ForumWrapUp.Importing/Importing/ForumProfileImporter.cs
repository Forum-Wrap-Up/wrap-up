using FluentResults;
using ForumFree.Net.Models;
using ForumWrapUp.Importing.ForumFree;

namespace ForumWrapUp.Importing;

public sealed class ForumProfileImporter
{
    private readonly IForumFreeApiClient _forumApiClient;

    public ForumProfileImporter(IForumFreeApiClient forumApiClient)
    {
        _forumApiClient = forumApiClient;
    }

    public async Task<Result<UserProfile>> GetByMidAsync(int mid, CancellationToken cancellationToken = default)
    {
        Result<ProfileResponse> result = await _forumApiClient.GetProfileByIdAsync(mid, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (result.IsFailed)
            return Result.Fail<UserProfile>(result.Errors);

        ProfileResponse response = result.Value;
        UserProfile[] profiles = response.Profiles.Values.Where(candidate => candidate.Id == mid).Take(2).ToArray();

        if (profiles.Length != 1)
            return Result.Fail<UserProfile>(new ImportError(ImportErrorCode.InvalidResponse, "The forum API did not return exactly one matching profile."));

        return Result.Ok(profiles[0]);
    }
}
