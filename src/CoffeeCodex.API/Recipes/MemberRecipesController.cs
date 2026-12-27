using CoffeeCodex.API.Authentication;
using CoffeeCodex.API.Profiles;
using CoffeeCodex.Application.Recipes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CoffeeCodex.API.Recipes;

public sealed record CreatedRecipe(Guid Id);

/// <summary>Recipes that members write, and their review by moderators.</summary>
[ApiController]
[Authorize]
[Refusals]
public sealed class MemberRecipesController(IRecipeService recipes, SignedInMember member) : ControllerBase
{
    [HttpGet("/me/recipes")]
    public Task<IReadOnlyList<OwnRecipeDto>> GetOwn(CancellationToken cancellationToken) =>
        recipes.GetOwnAsync(User.GetSubject()!, cancellationToken);

    /// <summary>For the author, and for moderators whoever wrote it.</summary>
    [HttpGet("/me/recipes/{id:guid}")]
    public async Task<ActionResult<RecipeForReviewDto>> GetForEdit(Guid id, CancellationToken cancellationToken) =>
        await recipes.GetForEditAsync(User.GetSubject()!, id, cancellationToken) is { } recipe ? recipe : NotFound();

    [HttpPost("/me/recipes")]
    public async Task<CreatedRecipe> Create([FromBody] RecipeDraft draft, CancellationToken cancellationToken) =>
        new(await recipes.CreateAsync(
            await member.EnsureProfileAsync(HttpContext, cancellationToken),
            draft,
            cancellationToken));

    [HttpPut("/me/recipes/{id:guid}")]
    public async Task<IActionResult> Edit(Guid id, [FromBody] RecipeDraft draft, CancellationToken cancellationToken)
    {
        await recipes.EditAsync(User.GetSubject()!, id, draft, cancellationToken);
        return NoContent();
    }

    [HttpGet("/mod/recipes")]
    [Authorize(Policy = AuthorizationPolicyNames.ModeratorOrAdmin)]
    public Task<IReadOnlyList<RecipeForReviewDto>> GetQueue(CancellationToken cancellationToken) =>
        recipes.GetQueueAsync(cancellationToken);

    [HttpPost("/mod/recipes/{id:guid}/review")]
    [Authorize(Policy = AuthorizationPolicyNames.ModeratorOrAdmin)]
    public async Task<IActionResult> Review(
        Guid id,
        [FromBody] ReviewRecipeCommand command,
        CancellationToken cancellationToken)
    {
        await recipes.ReviewAsync(User.GetSubject()!, id, command, cancellationToken);
        return NoContent();
    }
}
