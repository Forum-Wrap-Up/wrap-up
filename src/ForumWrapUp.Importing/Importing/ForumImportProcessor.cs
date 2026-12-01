using FluentResults;
using ForumWrapUp.Data.Entities;

namespace ForumWrapUp.Importing;

public sealed class ForumImportProcessor
{
    private readonly ForumProfileService _profileService;
    private readonly ForumPostPageImporter _pageImporter;
    private readonly ForumRawDataSynchronizer _rawDataSynchronizer;

    public ForumImportProcessor(ForumProfileService profileService, ForumPostPageImporter pageImporter, ForumRawDataSynchronizer rawDataSynchronizer)
    {
        _profileService = profileService;
        _pageImporter = pageImporter;
        _rawDataSynchronizer = rawDataSynchronizer;
    }

    public async Task<Result> ProcessAsync(ImportOperation operation, CancellationToken cancellationToken)
    {
        Result<ForumImportDateRange> dateRange = ForumImportDateRange.Create(operation.FromDate, operation.ToDate);
        if (dateRange.IsFailed)
            return Result.Fail(dateRange.Errors);

        Result<bool> profile = await _profileService.RefreshIfUninitializedAsync(operation.Mid, cancellationToken);
        if (profile.IsFailed)
            return Result.Fail(profile.Errors);

        Result<ForumPostImportBatch> posts = await _pageImporter.FetchAsync(operation, dateRange.Value, cancellationToken);
        if (posts.IsFailed)
            return Result.Fail(posts.Errors);

        return await _rawDataSynchronizer.SynchronizeAsync(operation, posts.Value, dateRange.Value, cancellationToken);
    }
}
