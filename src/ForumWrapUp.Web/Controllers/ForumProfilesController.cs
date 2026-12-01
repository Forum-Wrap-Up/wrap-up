using FluentResults;
using ForumWrapUp.Data.Entities.Raw;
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
[Route("api/admin/forum-profiles")]
public sealed class ForumProfilesController : ControllerBase
{
    private readonly ForumProfileApplicationService _profileService;

    public ForumProfilesController(ForumProfileApplicationService profileService)
    {
        _profileService = profileService;
    }

    [HttpPost("{mid:int}/refresh")]
    [ProducesResponseType(typeof(ForumProfileResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status502BadGateway)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<ForumProfileResponse>> Refresh(int mid, CancellationToken cancellationToken)
    {
        Result<ForumProfile> result = await _profileService.RefreshAsync(mid, cancellationToken);
        if (result.HasError<ApplicationError>(error => error.Code == ApplicationErrorCode.PersistenceFailure))
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "Unable to save the forum profile.");

        if (result.IsFailed)
        {
            string title = result.HasError<ApplicationError>(error => error.Code == ApplicationErrorCode.InvalidExternalResponse)
                ? "ForumFree returned an invalid profile response."
                : "Unable to retrieve the ForumFree profile.";
            return Problem(
                statusCode: StatusCodes.Status502BadGateway,
                title: title);
        }

        return ForumProfileResponse.FromProfile(result.Value);
    }
}
