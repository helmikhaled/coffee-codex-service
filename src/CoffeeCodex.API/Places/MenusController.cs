using CoffeeCodex.API.Authentication;
using CoffeeCodex.API.Profiles;
using CoffeeCodex.Application.Places;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CoffeeCodex.API.Places;

/// <summary>Which cafes serve which drinks: menus from moderators, and a yes or no from members.</summary>
[ApiController]
[Authorize]
[Refusals]
public sealed class MenusController(IMenuService menus, SignedInMember member) : ControllerBase
{
    [HttpPut("/me/serves")]
    public async Task<IActionResult> Answer([FromBody] AnswerDrinkCommand command, CancellationToken cancellationToken)
    {
        await menus.AnswerAsync(await member.EnsureProfileAsync(HttpContext, cancellationToken), command, cancellationToken);
        return NoContent();
    }

    [HttpGet("/mod/menus")]
    [Authorize(Policy = AuthorizationPolicyNames.ModeratorOrAdmin)]
    public Task<IReadOnlyList<MenuDto>> GetAll(CancellationToken cancellationToken) => menus.GetAllAsync(cancellationToken);

    [HttpPut("/mod/menus/{id:guid}")]
    [Authorize(Policy = AuthorizationPolicyNames.ModeratorOrAdmin)]
    public async Task<IActionResult> Save(Guid id, [FromBody] SaveMenuCommand command, CancellationToken cancellationToken)
    {
        await menus.SaveAsync(User.GetSubject()!, id, command, cancellationToken);
        return NoContent();
    }
}
