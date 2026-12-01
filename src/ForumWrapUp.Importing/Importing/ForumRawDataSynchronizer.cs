using FluentResults;
using ForumWrapUp.Data;
using ForumWrapUp.Data.Entities;
using ForumWrapUp.Data.Entities.Raw;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace ForumWrapUp.Importing;

public sealed class ForumRawDataSynchronizer
{
    private readonly ForumWrapUpDbContext _dbContext;
    private readonly ForumRawReferenceSynchronizer _referenceSynchronizer;
    private readonly ForumRawPostSynchronizer _postSynchronizer;

    public ForumRawDataSynchronizer(ForumWrapUpDbContext dbContext, ForumRawReferenceSynchronizer referenceSynchronizer, ForumRawPostSynchronizer postSynchronizer)
    {
        _dbContext = dbContext;
        _referenceSynchronizer = referenceSynchronizer;
        _postSynchronizer = postSynchronizer;
    }

    public async Task<Result> SynchronizeAsync(ImportOperation operation, ForumPostImportBatch batch, ForumImportDateRange dateRange, CancellationToken cancellationToken)
    {
        await using IDbContextTransaction transaction =
            await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        UserAccount? user = await _dbContext.UserAccounts
            .SingleOrDefaultAsync(account => account.Mid == operation.Mid, cancellationToken);

        if (user is null)
            return Result.Fail(new ImportError(ImportErrorCode.NotFound, $"No local account exists for MID {operation.Mid}."));

        ForumInstance? forum = await _dbContext.ForumInstances
            .SingleOrDefaultAsync(item => item.ApiForumId == batch.ApiForumId, cancellationToken);

        if (forum is null)
            _dbContext.ForumInstances.Add(new ForumInstance { ApiForumId = batch.ApiForumId });

        ForumRawReferences references = await _referenceSynchronizer.SynchronizeAsync(batch.ApiForumId, batch.PostsById, cancellationToken);

        Result posts = await _postSynchronizer.SynchronizeAsync(operation.Mid, batch, references, dateRange, cancellationToken);
        if (posts.IsFailed)
            return posts;

        operation.Status = ImportOperationStatus.Succeeded;
        operation.CompletedAtUtc = DateTime.UtcNow;
        operation.ErrorMessage = null;

        await _dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Result.Ok();
    }
}
