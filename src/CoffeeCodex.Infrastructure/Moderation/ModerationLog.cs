using CoffeeCodex.Domain.Moderation;
using CoffeeCodex.Infrastructure.Storage;

namespace CoffeeCodex.Infrastructure.Moderation;

/// <summary>Everything moderators and admins did, newest first in each month.</summary>
internal sealed class ModerationLog(TableStorage storage)
{
    /// <summary>Written before the change it describes, so that no change is ever missing from the log.</summary>
    /// <returns>Takes the entry back, for when the change was not made after all.</returns>
    public async Task<Func<Task>> AddAsync(ModerationLogEntry entry, CancellationToken cancellationToken)
    {
        var partition = $"log_{entry.CreatedAt:yyyy-MM}";
        var key = $"{DateTime.MaxValue.Ticks - entry.CreatedAt.Ticks:D19}_{entry.Id:D}";
        await storage.SaveAsync(Tables.Moderation, partition, [Change.Add(key, entry)], cancellationToken);
        return () => storage.SaveAsync(Tables.Moderation, partition, [Change.Delete(key)], CancellationToken.None);
    }
}
