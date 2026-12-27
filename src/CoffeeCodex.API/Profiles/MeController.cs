using CoffeeCodex.API.Authentication;
using CoffeeCodex.Application.Profiles;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace CoffeeCodex.API.Profiles;

[ApiController]
[Route("me")]
[Authorize]
public sealed class MeController(
    ProfileService profileService,
    IAccountDeletion accountDeletion,
    IOptions<Auth0Settings> auth0Settings) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ProfileDto>> Get(CancellationToken cancellationToken)
    {
        if (User.GetSubject() is not { Length: > 0 } subject)
        {
            return Unauthorized();
        }

        var accessToken = Request.Headers.Authorization.ToString().Split(' ', 2)[^1];

        return await profileService.GetOrCreateAsync(
            subject,
            accessToken,
            auth0Settings.Value.AdminSubjects.Contains(subject, StringComparer.Ordinal),
            checkEmail: true,
            cancellationToken);
    }

    [HttpPut]
    [ProducesResponseType(typeof(ProfileDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProfileDto>> Update(
        [FromBody] UpdateProfileCommand command,
        CancellationToken cancellationToken)
    {
        try
        {
            var profile = await profileService.UpdateAsync(User.GetSubject()!, command, cancellationToken);
            return profile is null ? NotFound() : profile;
        }
        catch (ValidationException exception)
        {
            foreach (var error in exception.Errors)
            {
                ModelState.AddModelError(error.PropertyName, error.ErrorMessage);
            }

            return ValidationProblem(ModelState);
        }
    }

    /// <summary>Deletes everything of the person who asks, at once.</summary>
    [HttpDelete]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete([FromQuery] bool keepRecipes, CancellationToken cancellationToken)
    {
        await accountDeletion.DeleteAsync(User.GetSubject()!, keepRecipes, cancellationToken);
        return NoContent();
    }
}
