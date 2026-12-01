using FluentResults;
using ForumWrapUp.Data.Entities;

namespace ForumWrapUp.Importing;

public interface IForumDataImportService
{
    Task<Result<ImportOperation>> QueueUserDataImportAsync(int mid, DateOnly fromDate, DateOnly toDate, CancellationToken cancellationToken = default);

    Task<Result<ImportOperation>> GetOperationAsync(Guid operationId, CancellationToken cancellationToken = default);
}
