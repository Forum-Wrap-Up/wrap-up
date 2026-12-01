using FluentResults;
using ForumFree.Net.Models;
using ForumWrapUp.Data.Entities.Raw;
using ForumWrapUp.Importing;
using ForumWrapUp.Importing.ForumFree;

namespace ForumWrapUp.Web.Services;

public sealed class ForumProfileApplicationService
{
    private readonly ForumProfileImporter _importer;
    private readonly ForumProfileService _profiles;
    private readonly IForumGuidVerificationService _verification;
    private readonly ILogger<ForumProfileApplicationService> _logger;

    public ForumProfileApplicationService(ForumProfileImporter importer, ForumProfileService profiles, IForumGuidVerificationService verification, ILogger<ForumProfileApplicationService> logger)
    {
        _importer = importer;
        _profiles = profiles;
        _verification = verification;
        _logger = logger;
    }

    public async Task<Result<UserProfile>> FindAsync(int mid, CancellationToken cancellationToken)
    {
        Result<UserProfile> result = await _importer.GetByMidAsync(mid, cancellationToken);
        return result.ToApplicationResult();
    }

    public async Task<Result<ForumProfile>> RefreshAsync(int mid, CancellationToken cancellationToken)
    {
        Result<UserProfile> profile = await FindAsync(mid, cancellationToken);
        if (profile.IsFailed)
            return Result.Fail<ForumProfile>(profile.Errors);

        return await PersistenceResult.ExecuteAsync(async () =>
        {
            ForumProfile savedProfile = await _profiles.SaveAsync(profile.Value, cancellationToken);
            return Result.Ok(savedProfile);
        }, _logger, cancellationToken);
    }

    public async Task<Result<bool>> VerifyGuidAsync(int mid, Guid code, CancellationToken cancellationToken)
    {
        Result<bool> result = await _verification.VerifyAsync(mid, code, cancellationToken);
        return result.ToApplicationResult();
    }
}
