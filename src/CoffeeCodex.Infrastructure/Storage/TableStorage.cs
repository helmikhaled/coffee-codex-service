using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Azure;
using Azure.Data.Tables;

namespace CoffeeCodex.Infrastructure.Storage;

internal static class Tables
{
    /// <summary>Everything of one person in one partition, so it can be saved together.</summary>
    public const string Members = "Members";

    /// <summary>Finds a person by sign-in or handle, and keeps those unique.</summary>
    public const string Lookups = "Lookups";

    /// <summary>Places and recipes.</summary>
    public const string Catalogue = "Catalogue";

    /// <summary>Can always be made again from <see cref="Members"/>.</summary>
    public const string ReadModels = "ReadModels";

    public const string Moderation = "Moderation";

    public static IReadOnlyList<string> All { get; } = [Members, Lookups, Catalogue, ReadModels, Moderation];
}

/// <param name="ETag">The version that was read. Saving with it fails when the row has changed since.</param>
internal sealed record Row<T>(string Key, T Value, ETag ETag);

/// <summary>Someone else changed the same rows first, and nothing was saved. Read again and retry.</summary>
internal sealed class ConflictException(Exception inner) : Exception("The rows changed in the meantime.", inner);

/// <summary>One step of a save. All steps of a save happen, or none.</summary>
internal sealed record Change(TableTransactionActionType Type, string Key, object? Value, ETag ETag)
{
    /// <summary>Fails when the row exists.</summary>
    public static Change Add(string key, object value) => new(TableTransactionActionType.Add, key, value, default);

    /// <summary>Fails when the row is no longer the one that was read.</summary>
    public static Change Update(string key, object value, ETag eTag) =>
        new(TableTransactionActionType.UpdateReplace, key, value, eTag);

    public static Change Put(string key, object value) =>
        new(TableTransactionActionType.UpsertReplace, key, value, default);

    /// <summary>Fails when the row is not there.</summary>
    public static Change Delete(string key) => new(TableTransactionActionType.Delete, key, null, ETag.All);
}

/// <summary>Keeps each row's value as JSON, split over columns because one holds at most 64 KB.</summary>
internal sealed class TableStorage(TableServiceClient service, StorageNames names)
{
    public const int MaxChanges = 100;

    private const int ColumnLength = 32_000;
    private const int MaxAttempts = 15;

    private static readonly JsonSerializerOptions Json = new()
    {
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };

    public TableClient Client(string table) => service.GetTableClient(names.Table(table));

    public static string ToJson(object value) => JsonSerializer.Serialize(value, value.GetType(), Json);

    /// <summary>For changing something that came from a cache.</summary>
    public static T Copy<T>(T value) => JsonSerializer.Deserialize<T>(ToJson(value!), Json)!;

    public static Row<T> ToRow<T>(TableEntity entity) =>
        new(entity.RowKey, JsonSerializer.Deserialize<T>(ReadJson(entity), Json)!, entity.ETag);

    public async Task<Row<T>?> FindAsync<T>(
        string table,
        string partition,
        string key,
        CancellationToken cancellationToken)
    {
        var found = await Client(table).GetEntityIfExistsAsync<TableEntity>(partition, key, null, cancellationToken);
        return found.HasValue ? ToRow<T>(found.Value!) : null;
    }

    /// <param name="filter">Applies to the rows of this partition.</param>
    public async Task<List<TableEntity>> ListAsync(
        string table,
        string partition,
        CancellationToken cancellationToken,
        string? filter = null)
    {
        var query = TableClient.CreateQueryFilter($"PartitionKey eq {partition}");
        var rows = new List<TableEntity>();
        await foreach (var row in Client(table).QueryAsync<TableEntity>(
            filter is null ? query : $"{query} and {filter}",
            cancellationToken: cancellationToken))
        {
            rows.Add(row);
        }

        return rows;
    }

    /// <summary>Saves everything or nothing, for up to <see cref="MaxChanges"/> rows of one partition.</summary>
    /// <returns>The new versions, in the same order.</returns>
    /// <exception cref="ConflictException">Something changed since it was read.</exception>
    public async Task<IReadOnlyList<ETag>> SaveAsync(
        string table,
        string partition,
        IReadOnlyCollection<Change> changes,
        CancellationToken cancellationToken)
    {
        try
        {
            var saved = await Client(table).SubmitTransactionAsync(
                changes.Select(change => new TableTransactionAction(
                    change.Type,
                    ToEntity(partition, change),
                    change.ETag)),
                cancellationToken);
            return saved.Value.Select(response => response.Headers.ETag ?? default).ToList();
        }
        catch (RequestFailedException exception) when (exception.Status is 404 or 409 or 412)
        {
            throw new ConflictException(exception);
        }
    }

    /// <summary>Does nothing when the row is not there.</summary>
    public async Task DeleteAsync(string table, string partition, string key, CancellationToken cancellationToken) =>
        await Client(table).DeleteEntityAsync(partition, key, ETag.All, cancellationToken);

    /// <summary>Runs the whole action again, reads included, when someone else was first.</summary>
    public static async Task<T> RetryAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await action();
            }
            catch (ConflictException) when (attempt < MaxAttempts)
            {
                await Task.Delay(Random.Shared.Next(5, 20 * Math.Min(attempt, 10)), cancellationToken);
            }
        }
    }

    private static TableEntity ToEntity(string partition, Change change)
    {
        var entity = new TableEntity(partition, change.Key);
        if (change.Value is not null)
        {
            foreach (var (index, part) in ToJson(change.Value).Chunk(ColumnLength).Index())
            {
                entity[$"Json{index}"] = new string(part);
            }
        }

        return entity;
    }

    private static string ReadJson(TableEntity entity) => string.Concat(
        Enumerable.Range(0, entity.Count).Select(index => entity.GetString($"Json{index}")).TakeWhile(part => part is not null));
}
