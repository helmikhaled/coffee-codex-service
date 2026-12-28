using System.ComponentModel.DataAnnotations;
using CoffeeCodex.API.Authentication;
using CoffeeCodex.Application.Moderation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CoffeeCodex.API.Moderation;

/// <summary>Every cafe and recipe in two lists for moderators, the newest first unless asked otherwise.</summary>
[ApiController]
[Authorize(Policy = AuthorizationPolicyNames.ModeratorOrAdmin)]
public sealed class OverviewController(IOverview overview) : ControllerBase
{
    /// <param name="attention">Only the cafes that a moderator may want to look at.</param>
    [HttpGet("/mod/overview/places")]
    public Task<OverviewPageDto<PlaceOverviewDto>> GetPlaces(
        [FromQuery, StringLength(80)] string? search,
        CancellationToken cancellationToken,
        [FromQuery, EnumDataType(typeof(PlaceColumn))] PlaceColumn sort = PlaceColumn.Added,
        [FromQuery] bool descending = true,
        [FromQuery] bool attention = false,
        [FromQuery, Range(1, 100_000)] int page = 1,
        [FromQuery, Range(1, 50)] int pageSize = 20) =>
        overview.GetPlacesAsync(new(search, sort, descending, attention, page, pageSize), cancellationToken);

    /// <summary>One cafe, with the others that may be the same.</summary>
    [HttpGet("/mod/overview/places/{id:guid}")]
    public async Task<ActionResult<PlaceDetailDto>> GetPlace(Guid id, CancellationToken cancellationToken) =>
        await overview.GetPlaceAsync(id, cancellationToken) is { } place ? place : NotFound();

    /// <param name="attention">Only the recipes that a moderator may want to look at.</param>
    [HttpGet("/mod/overview/recipes")]
    public Task<OverviewPageDto<RecipeOverviewDto>> GetRecipes(
        [FromQuery, StringLength(80)] string? search,
        CancellationToken cancellationToken,
        [FromQuery, EnumDataType(typeof(RecipeColumn))] RecipeColumn sort = RecipeColumn.Added,
        [FromQuery] bool descending = true,
        [FromQuery] bool attention = false,
        [FromQuery, Range(1, 100_000)] int page = 1,
        [FromQuery, Range(1, 50)] int pageSize = 20) =>
        overview.GetRecipesAsync(new(search, sort, descending, attention, page, pageSize), cancellationToken);
}
