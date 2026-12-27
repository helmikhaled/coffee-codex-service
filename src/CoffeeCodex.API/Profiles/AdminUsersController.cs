using System.ComponentModel.DataAnnotations;
using CoffeeCodex.API.Authentication;
using CoffeeCodex.Application.Profiles;
using CoffeeCodex.Domain.Profiles;
using CoffeeCodex.Shared.Pagination;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CoffeeCodex.API.Profiles;

public sealed record ChangeRoleRequest(ProfileRole Role);

[ApiController]
[Route("admin/users")]
[Authorize(Policy = AuthorizationPolicyNames.AdminOnly)]
public sealed class AdminUsersController(ProfileService profileService) : ControllerBase
{
    /// <summary>Everyone, or those whose name or handle matches, newest first. A page past the end gives the last one.</summary>
    [HttpGet]
    public async Task<ActionResult<PagedResponse<ProfileDto>>> Search(
        [FromQuery] string? search,
        CancellationToken cancellationToken,
        [FromQuery, Range(1, 100_000)] int page = 1,
        [FromQuery, Range(1, 50)] int pageSize = 20) =>
        Ok(await profileService.SearchAsync(search, page, pageSize, cancellationToken));

    [HttpPut("{id:guid}/role")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ChangeRole(
        [FromRoute] Guid id,
        [FromBody] ChangeRoleRequest request,
        CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(request.Role))
        {
            ModelState.AddModelError(nameof(request.Role), "Role must be Member, Moderator or Admin.");
            return ValidationProblem(ModelState);
        }

        return await profileService.ChangeRoleAsync(User.GetSubject()!, id, request.Role, cancellationToken) switch
        {
            ChangeRoleResult.Changed => NoContent(),
            ChangeRoleResult.OwnRole => Problem("You cannot change your own role.", statusCode: StatusCodes.Status409Conflict),
            _ => NotFound(),
        };
    }
}
