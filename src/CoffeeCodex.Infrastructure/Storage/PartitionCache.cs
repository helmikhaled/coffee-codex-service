using Azure.Data.Tables;

namespace CoffeeCodex.Infrastructure.Storage;

/// <summary>
/// All rows of one partition in memory, which keeps reading and searching quick. Only changed rows are fetched again.
/// The rows are shared, so never change their values; use <see cref="TableStorage.Copy{T}"/> first. Rows are never deleted.
/// </summary>
internal sealed class PartitionCache<T>(TableStorage storage, string table, string partition)
{
    /// <summary>Its version changes with every new row, which lets only one person at a time add something.</summary>
    public const string GuardKey = "_guard";

    /// <summary>How old public lists may be on other copies of the API.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromSeconds(30);

    /// <summary>Rows saved at almost the same moment may appear slightly out of order.</summary>
    private static readonly TimeSpan Overlap = TimeSpan.FromSeconds(5);

    private readonly SemaphoreSlim _refreshing = new(1, 1);
    private volatile IReadOnlyDictionary<Guid, Row<T>> _rows = new Dictionary<Guid, Row<T>>();
    private DateTimeOffset? _latest;
    private long _startedAt = long.MinValue;
    private long _changedAt;

    public async Task<IReadOnlyDictionary<Guid, Row<T>>> GetAsync(CancellationToken cancellationToken)
    {
        if (_startedAt == long.MinValue || Environment.TickCount64 - Volatile.Read(ref _startedAt) > MaxAge.TotalMilliseconds)
        {
            await RefreshAsync(cancellationToken);
        }

        return _rows;
    }

    /// <summary>Includes everything that was saved before the call.</summary>
    public async Task<IReadOnlyDictionary<Guid, Row<T>>> RefreshAsync(CancellationToken cancellationToken)
    {
        var calledAt = Environment.TickCount64;
        await _refreshing.WaitAsync(cancellationToken);
        try
        {
            // A refresh that began after this call has what it needs.
            if (_startedAt <= calledAt)
            {
                await FetchAsync(cancellationToken);
            }

            return _rows;
        }
        finally
        {
            _refreshing.Release();
        }
    }

    private async Task FetchAsync(CancellationToken cancellationToken)
    {
        var startedAt = Environment.TickCount64;
        var overlap = startedAt - _changedAt > 2 * Overlap.TotalMilliseconds ? TimeSpan.Zero : Overlap;
        var filter = _latest is { } latest ? TableClient.CreateQueryFilter($"Timestamp gt {latest - overlap}") : null;
        var fetched = await storage.ListAsync(table, partition, cancellationToken, filter);

        var rows = new Dictionary<Guid, Row<T>>(_rows);
        var isChanged = false;
        foreach (var entity in fetched)
        {
            _latest = _latest > entity.Timestamp ? _latest : entity.Timestamp;
            if (entity.RowKey == GuardKey)
            {
                continue;
            }

            var id = Guid.Parse(entity.RowKey);
            if (!rows.TryGetValue(id, out var known) || known.ETag != entity.ETag)
            {
                rows[id] = TableStorage.ToRow<T>(entity);
                isChanged = true;
            }
        }

        if (isChanged)
        {
            _rows = rows;
            _changedAt = startedAt;
        }

        Volatile.Write(ref _startedAt, startedAt);
    }
}
