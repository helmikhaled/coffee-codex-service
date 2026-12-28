using CoffeeCodex.Domain.Places;
using CoffeeCodex.Domain.Recipes;

namespace CoffeeCodex.Application.Moderation;

/// <summary>What a list for moderators shows.</summary>
/// <param name="Search">Words that all have to be there, in any order.</param>
public sealed record OverviewQuery<TColumn>(
    string? Search,
    TColumn Sort,
    bool Descending,
    bool NeedsAttention,
    int Page,
    int PageSize)
    where TColumn : struct, Enum;

public enum PlaceColumn
{
    Name = 0,
    Area = 1,
    Drinks = 2,
    Cups = 3,
    Position = 4,
    Status = 5,
    Added = 6,
    Updated = 7,
}

public enum RecipeColumn
{
    Name = 0,
    Author = 1,
    Brews = 2,
    Status = 3,
    Added = 4,
    Updated = 5,
}

/// <summary>Why a moderator may want to look at something.</summary>
public enum Attention
{
    Reported = 0,

    /// <summary>For places. Without a position it never shows for "near me".</summary>
    NoPosition = 1,
    OutsideKlangValley = 2,
    MaybeTwice = 3,

    /// <summary>For recipes.</summary>
    WaitsForApproval = 4,
    NewPictures = 5,
    Changed = 6,
}

/// <param name="Drinks">How many are on its own menu, or on that of its chain.</param>
/// <param name="Cups">How many cups people logged there, private ones too.</param>
public sealed record PlaceOverviewDto(
    Guid Id,
    string Name,
    string Area,
    string? Address,
    int Drinks,
    int Cups,
    bool HasPosition,
    PlaceStatus Status,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    IReadOnlyList<Attention> Attention);

/// <param name="IsStreetPosition">The position is only the middle of its street or building.</param>
/// <param name="OsmId">Null for a place that someone added. The others follow the map.</param>
/// <param name="Twins">Places that may be the same one, the nearest first.</param>
public sealed record PlaceDetailDto(
    PlaceOverviewDto Place,
    double? Latitude,
    double? Longitude,
    bool IsStreetPosition,
    string? OsmId,
    IReadOnlyList<PlaceTwinDto> Twins);

/// <param name="Metres">From the other place. Null when either has no position.</param>
/// <param name="IsRoughly">One of the two positions is only the middle of a street.</param>
public sealed record PlaceTwinDto(PlaceOverviewDto Place, double? Latitude, double? Longitude, int? Metres, bool IsRoughly);

/// <param name="Author">Empty when they deleted their account.</param>
/// <param name="Brews">How many times people logged that they brewed it.</param>
public sealed record RecipeOverviewDto(
    Guid Id,
    string Name,
    string Author,
    int Brews,
    RecipeStatus Status,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    IReadOnlyList<Attention> Attention);

/// <param name="AttentionCount">How many of everything that matches the search need attention.</param>
public sealed record OverviewPageDto<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount, int AttentionCount);

/// <summary>Every cafe and recipe whatever its status, for the people who look after them. It changes nothing.</summary>
public interface IOverview
{
    /// <summary>A page past the end gives the last one.</summary>
    Task<OverviewPageDto<PlaceOverviewDto>> GetPlacesAsync(OverviewQuery<PlaceColumn> query, CancellationToken cancellationToken);

    /// <summary>Null when there is none.</summary>
    Task<PlaceDetailDto?> GetPlaceAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>A page past the end gives the last one.</summary>
    Task<OverviewPageDto<RecipeOverviewDto>> GetRecipesAsync(OverviewQuery<RecipeColumn> query, CancellationToken cancellationToken);
}
