using CoffeeCodex.API.Authentication;
using CoffeeCodex.Application.Places;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CoffeeCodex.API.Places;

[ApiController]
public sealed class CatalogController(ICatalogSearch search, IPlaceImporter importer) : ControllerBase
{
    [HttpGet("/areas")]
    public Task<IReadOnlyList<AreaDto>> GetAreas(CancellationToken cancellationToken) =>
        search.GetAreasAsync(cancellationToken);

    /// <summary>Cafes, drinks and recipes, allowing for typing mistakes.</summary>
    [HttpGet("/search")]
    public Task<SearchResultsDto> Search(
        [FromQuery(Name = "q")] string? query,
        [FromQuery] string? area,
        CancellationToken cancellationToken) =>
        search.SearchAsync(new CatalogQuery(query, area), cancellationToken);

    /// <summary>Cafes for a drink and recipes to make it. A POST, so that no position ends up in an address or a log.</summary>
    [HttpPost("/drinks/{slug}/places")]
    public async Task<ActionResult<DrinkPlacesDto>> FindForDrink(
        string slug,
        [FromBody] DrinkPlacesQuery query,
        CancellationToken cancellationToken) =>
        await search.FindForDrinkAsync(slug, query, cancellationToken) is { } found ? found : NotFound();

    /// <summary>What people logged last, without who.</summary>
    [HttpGet("/cups/latest")]
    public Task<IReadOnlyList<LatestCupDto>> GetLatestCups(CancellationToken cancellationToken) =>
        search.GetLatestCupsAsync(cancellationToken);

    [HttpGet("/places/{id:guid}")]
    public async Task<ActionResult<PlaceSummaryDto>> GetPlace(Guid id, CancellationToken cancellationToken) =>
        await search.GetPlaceAsync(id, includePending: false, cancellationToken) is { } place ? place : NotFound();

    /// <summary>The place list for anyone to reuse, as OpenStreetMap's licence asks.</summary>
    [HttpGet("/places/open-data")]
    [ResponseCache(Duration = 3600)]
    public Task<OpenPlacesDto> GetOpenData(CancellationToken cancellationToken) =>
        importer.ExportAsync(cancellationToken);

    [HttpPost("/admin/places/import")]
    [Authorize(Policy = AuthorizationPolicyNames.AdminOnly)]
    public async Task<ActionResult<PlaceImportResult>> Import(CancellationToken cancellationToken)
    {
        try
        {
            return await importer.ImportFromMapAsync(cancellationToken);
        }
        catch (MapDataException exception)
        {
            return Problem(exception.Message, statusCode: StatusCodes.Status502BadGateway);
        }
    }
}
