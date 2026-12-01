using FluentResults;
using ForumFree.Net.Models;
using ForumWrapUp.Data;
using ForumWrapUp.Data.Entities.Raw;
using Microsoft.EntityFrameworkCore;

namespace ForumWrapUp.Importing;

public sealed class ForumProfileService
{
    private readonly ForumWrapUpDbContext _dbContext;
    private readonly ForumProfileImporter _profileImporter;

    public ForumProfileService(ForumWrapUpDbContext dbContext, ForumProfileImporter profileImporter)
    {
        _dbContext = dbContext;
        _profileImporter = profileImporter;
    }

    public async Task<Result<ForumProfile>> AddOrRefreshAsync(int mid, CancellationToken cancellationToken)
    {
        Result<UserProfile> profile = await _profileImporter.GetByMidAsync(mid, cancellationToken);
        if (profile.IsFailed)
            return Result.Fail<ForumProfile>(profile.Errors);

        ForumProfile saved = await SaveAsync(profile.Value, cancellationToken);
        return Result.Ok(saved);
    }

    public async Task<ForumProfile> SaveAsync(UserProfile profile, CancellationToken cancellationToken)
    {
        int mid = profile.Id;
        ForumProfile? forumProfile = await _dbContext.ForumProfiles
            .SingleOrDefaultAsync(item => item.Mid == mid, cancellationToken);

        if (forumProfile is null)
        {
            forumProfile = new ForumProfile { Mid = mid };
            _dbContext.ForumProfiles.Add(forumProfile);
        }

        forumProfile.Nickname = profile.Nickname;
        forumProfile.AvatarUrl = profile.Avatar;
        forumProfile.ForumRegisteredAtUtc = profile.Registration.UtcDateTime;
        forumProfile.ForumMessageCount = profile.Messages;
        forumProfile.IsBanned = profile.Banned != 0;
        forumProfile.LastSyncedAtUtc = DateTime.UtcNow;

        await _dbContext.SaveChangesAsync(cancellationToken);

        return forumProfile;
    }

    public async Task<Result<bool>> RefreshIfUninitializedAsync(int mid, CancellationToken cancellationToken)
    {
        bool profileInitialized = await _dbContext.ForumProfiles
            .AnyAsync(
                profile => profile.Mid == mid && profile.LastSyncedAtUtc != null,
                cancellationToken);

        if (profileInitialized)
            return Result.Ok(false);

        Result<ForumProfile> refreshed = await AddOrRefreshAsync(mid, cancellationToken);
        return refreshed.IsFailed ? Result.Fail<bool>(refreshed.Errors) : Result.Ok(true);
    }
}
