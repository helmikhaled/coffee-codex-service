using Azure;
using CoffeeCodex.Domain.Places;
using CoffeeCodex.Domain.Recipes;

namespace CoffeeCodex.Infrastructure.Storage;

/// <summary>Every place and recipe, whatever its status.</summary>
internal sealed class Catalogue(TableStorage storage)
{
    public const string PlacePartition = "place";
    public const string RecipePartition = "recipe";
    public const string MenuPartition = "menu";

    public PartitionCache<Place> Places { get; } = new(storage, Tables.Catalogue, PlacePartition);

    public PartitionCache<Recipe> Recipes { get; } = new(storage, Tables.Catalogue, RecipePartition);

    /// <summary>By the id of the cafe, or of the chain.</summary>
    public PartitionCache<Menu> Menus { get; } = new(storage, Tables.Catalogue, MenuPartition);

    public static string Key(Guid id) => id.ToString("D");

    /// <summary>Read this first, then refresh and look for copies, then save with the change it returns.</summary>
    public async Task<Change> GuardAsync(string partition, CancellationToken cancellationToken)
    {
        var guard = await storage.FindAsync<Guard>(Tables.Catalogue, partition, PartitionCache<Place>.GuardKey, cancellationToken);
        return guard is null
            ? Change.Add(PartitionCache<Place>.GuardKey, new Guard())
            : GuardAfter(guard.ETag);
    }

    public static Change GuardAfter(ETag eTag) => Change.Update(PartitionCache<Place>.GuardKey, new Guard(), eTag);

    public Task SaveAsync(string partition, IReadOnlyCollection<Change> changes, CancellationToken cancellationToken) =>
        storage.SaveAsync(Tables.Catalogue, partition, changes, cancellationToken);

    /// <summary>Changes the recipe as it is now. Returns null when there is none.</summary>
    /// <param name="change">Returns false to leave it as it is. Can run more than once.</param>
    public Task<Recipe?> ChangeRecipeAsync(
        Guid id,
        Func<Recipe, Task<bool>> change,
        CancellationToken cancellationToken) =>
        ChangeAsync(Recipes, RecipePartition, id, change, cancellationToken);

    /// <inheritdoc cref="ChangeRecipeAsync"/>
    public Task<Place?> ChangePlaceAsync(
        Guid id,
        Func<Place, Task<bool>> change,
        CancellationToken cancellationToken) =>
        ChangeAsync(Places, PlacePartition, id, change, cancellationToken);

    private Task<T?> ChangeAsync<T>(
        PartitionCache<T> cache,
        string partition,
        Guid id,
        Func<T, Task<bool>> change,
        CancellationToken cancellationToken)
        where T : class =>
        TableStorage.RetryAsync(
            async () =>
            {
                var row = await storage.FindAsync<T>(Tables.Catalogue, partition, Key(id), cancellationToken);
                if (row is not null && await change(row.Value))
                {
                    await SaveAsync(partition, [Change.Update(row.Key, row.Value, row.ETag)], cancellationToken);
                    await cache.RefreshAsync(cancellationToken);
                }

                return row?.Value;
            },
            cancellationToken);

    private sealed record Guard;
}
