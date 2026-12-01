using FluentResults;
using ForumWrapUp.Data.Entities;
using ForumWrapUp.Web.Errors;
using ForumWrapUp.Web.Models;
using ForumWrapUp.Web.Security;
using ForumWrapUp.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ForumWrapUp.Web.Controllers;

[ApiController]
[Authorize(Policy = AdminApiDefaults.AuthorizationPolicy)]
[Produces("application/json")]
[Route("api/admin/imports")]
public sealed class ForumImportsController : ControllerBase
{
    private const string StatusRouteName = "GetAdminForumImportOperation";

    private readonly ForumImportApplicationService _importService;

    public ForumImportsController(ForumImportApplicationService importService)
    {
        _importService = importService;
    }

    [HttpPost]
    [Consumes("application/json")]
    [ProducesResponseType(typeof(ForumImportOperationResponse), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ForumImportOperationResponse>> QueueImport(QueueForumImportRequest request, CancellationToken cancellationToken)
    {
        Result<ImportOperation> result = await _importService.QueueAsync(request.Mid, request.FromDate, request.ToDate, cancellationToken);
        if (result.HasError<ApplicationError>(error => error.Code == ApplicationErrorCode.Validation))
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Invalid import request.",
                Detail = result.Errors[0].Message
            });
        }
        if (result.IsFailed)
            return NotFound();

        ImportOperation operation = result.Value;
        string statusUrl = Url.RouteUrl(StatusRouteName, new { operationId = operation.Id })
            ?? throw new InvalidOperationException("The import status route could not be generated.");

        ForumImportOperationResponse response = ForumImportOperationResponse.FromOperation(operation, statusUrl);

        return AcceptedAtRoute(StatusRouteName, new { operationId = operation.Id }, response);
    }

    [HttpGet("{operationId:guid}", Name = StatusRouteName)]
    [ProducesResponseType(typeof(ForumImportOperationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ForumImportOperationResponse>> GetOperation(Guid operationId, CancellationToken cancellationToken)
    {
        Result<ImportOperation> result = await _importService.FindAsync(operationId, cancellationToken);
        if (result.IsFailed)
            return NotFound();

        string statusUrl = Url.RouteUrl(StatusRouteName, new { operationId })
            ?? throw new InvalidOperationException("The import status route could not be generated.");

        return ForumImportOperationResponse.FromOperation(result.Value, statusUrl);
    }
}
