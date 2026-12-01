using FluentResults;
using ForumWrapUp.Data.Entities;

namespace ForumWrapUp.Importing;

public sealed class ForumDataImportService : IForumDataImportService
{
    private readonly ForumImportOperationManager _operationManager;

    public ForumDataImportService(ForumImportOperationManager operationManager)
    {
        _operationManager = operationManager;
    }

    public async Task<Result<ImportOperation>> QueueUserDataImportAsync(int mid, DateOnly fromDate, DateOnly toDate, CancellationToken cancellationToken = default)
    {
        if (mid <= 0)
            return Result.Fail<ImportOperation>(new ImportError(ImportErrorCode.Validation, "MID must be positive."));

        Result<ForumImportDateRange> dateRange = ForumImportDateRange.Create(fromDate, toDate);
        if (dateRange.IsFailed)
            return Result.Fail<ImportOperation>(dateRange.Errors);

        return await _operationManager.CreateQueuedAsync(mid, fromDate, toDate, cancellationToken);
    }

    public async Task<Result<ImportOperation>> GetOperationAsync(Guid operationId, CancellationToken cancellationToken = default)
    {
        ImportOperation? operation = await _operationManager.GetOperationAsync(operationId, cancellationToken);
        return operation is null
            ? Result.Fail<ImportOperation>(new ImportError(ImportErrorCode.NotFound, "The import operation does not exist."))
            : Result.Ok(operation);
    }
}
