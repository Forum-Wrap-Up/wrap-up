using FluentResults;
using ForumWrapUp.Data.Entities;
using ForumWrapUp.Importing;

namespace ForumWrapUp.Web.Services;

public sealed class ForumImportApplicationService
{
    private readonly IForumDataImportService _imports;

    public ForumImportApplicationService(IForumDataImportService imports)
    {
        _imports = imports;
    }

    public async Task<Result<ImportOperation>> QueueAsync(int mid, DateOnly fromDate, DateOnly toDate, CancellationToken cancellationToken)
    {
        Result<ImportOperation> result = await _imports.QueueUserDataImportAsync(mid, fromDate, toDate, cancellationToken);
        return result.ToApplicationResult();
    }

    public async Task<Result<ImportOperation>> FindAsync(Guid operationId, CancellationToken cancellationToken)
    {
        Result<ImportOperation> result = await _imports.GetOperationAsync(operationId, cancellationToken);
        return result.ToApplicationResult();
    }
}
