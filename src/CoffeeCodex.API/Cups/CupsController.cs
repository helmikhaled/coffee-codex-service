using CoffeeCodex.API.Authentication;
using CoffeeCodex.API.Profiles;
using CoffeeCodex.Application.Cups;
using CoffeeCodex.Application.Places;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CoffeeCodex.API.Cups;

/// <summary>Logging cups, the person's own list, and adding places that are missing.</summary>
[ApiController]
[Route("me")]
[Authorize]
[Refusals]
public sealed class CupsController(
    ICupService cups,
    ICatalogSearch search,
    IPlaceLinkReader links,
    SignedInMember member) : ControllerBase
{
    /// <summary>What a drink can be ordered with, and the words for it.</summary>
    [HttpGet("/add-ons")]
    [AllowAnonymous]
    public IReadOnlyList<AddOnDto> GetAddOns() =>
        StartingLists.AddOns.Select(addOn => new AddOnDto(addOn.Id, addOn.Group, addOn.Words)).ToList();

    [HttpGet("/drinks")]
    [AllowAnonymous]
    public Task<IReadOnlyList<DrinkDto>> GetDrinks(CancellationToken cancellationToken) =>
        cups.GetDrinksAsync(cancellationToken);

    [HttpGet("cups")]
    public Task<IReadOnlyList<CupDto>> GetList(CancellationToken cancellationToken) =>
        cups.GetListAsync(User.GetSubject()!, cancellationToken);

    [HttpPost("cups")]
    public async Task<LogCupResult> Log([FromBody] LogCupCommand command, CancellationToken cancellationToken) =>
        await cups.LogAsync(await member.EnsureProfileAsync(HttpContext, cancellationToken), command, cancellationToken);

    [HttpPost("cups/import")]
    public async Task<ImportCupsResult> Import([FromBody] ImportCupsCommand command, CancellationToken cancellationToken) =>
        await cups.ImportAsync(await member.EnsureProfileAsync(HttpContext, cancellationToken), command, cancellationToken);

    /// <summary>Which cups were better, after the cup is saved. Answering is optional.</summary>
    [HttpPut("cups/{id:guid}/comparisons")]
    public async Task<ActionResult<LogCupResult>> Compare(
        Guid id,
        [FromBody] CompareCupCommand command,
        CancellationToken cancellationToken) =>
        await cups.CompareAsync(User.GetSubject()!, id, command.Comparisons ?? [], cancellationToken) is { } result ? result : NotFound();

    [HttpPut("cups/{id:guid}/price")]
    public async Task<IActionResult> SetPrice(
        Guid id,
        [FromBody] SetPriceCommand command,
        CancellationToken cancellationToken) =>
        await cups.SetPriceAsync(User.GetSubject()!, id, command.Price, cancellationToken) ? NoContent() : NotFound();

    [HttpDelete("cups/{id:guid}")]
    public async Task<IActionResult> Remove(Guid id, CancellationToken cancellationToken) =>
        await cups.RemoveAsync(User.GetSubject()!, id, cancellationToken) ? NoContent() : NotFound();

    /// <summary>Places to log a cup at, including new ones that are not confirmed yet.</summary>
    [HttpGet("places")]
    public async Task<IReadOnlyList<PlaceSummaryDto>> FindPlaces(
        [FromQuery(Name = "q")] string? query,
        CancellationToken cancellationToken) =>
        (await search.SearchAsync(new CatalogQuery(query, IncludePending: true), cancellationToken)).Places;

    [HttpGet("places/{id:guid}")]
    public async Task<ActionResult<PlaceSummaryDto>> GetPlace(Guid id, CancellationToken cancellationToken) =>
        await search.GetPlaceAsync(id, includePending: true, cancellationToken) is { } place ? place : NotFound();

    /// <summary>Suggests the details of a missing place from a Google link. Saves nothing.</summary>
    [HttpPost("places/from-link")]
    public Task<PlaceFromLink> ReadPlaceLink([FromBody] ReadPlaceLinkCommand command, CancellationToken cancellationToken) =>
        links.ReadAsync(command.Link, cancellationToken);

    [HttpPost("places")]
    public async Task<AddPlaceResult> AddPlace([FromBody] AddPlaceCommand command, CancellationToken cancellationToken) =>
        await cups.AddPlaceAsync(await member.EnsureProfileAsync(HttpContext, cancellationToken), command, cancellationToken);
}
