using System.IO.Compression;
using System.Text.Json;
using Azure.Data.Tables;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using CoffeeCodex.Domain.Photos;
using CoffeeCodex.Infrastructure.Moderation;
using CoffeeCodex.Infrastructure.Photos;
using CoffeeCodex.Infrastructure.Places;
using CoffeeCodex.Infrastructure.Profiles;
using CoffeeCodex.Infrastructure.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace CoffeeCodex.Infrastructure.ReadModels;

/// <summary>Once a day: copies all tables to one file, deletes uploads that nothing uses, and looks for missing positions.</summary>
internal sealed class NightlyJob(
    TableStorage storage,
    Members members,
    PhotoFiles photoFiles,
    DeletedAccounts deletedAccounts,
    [FromKeyedServices(StorageSetup.BackupContainer)] BlobContainerClient backups,
    IServiceScopeFactory scopes,
    TimeProvider timeProvider)
{
    private const int DaysToKeepBackups = 30;

    /// <summary>Some seconds each, in which ratings wait. The rest comes another night.</summary>
    private const int PositionsPerNight = 10;

    /// <summary>Someone may come back to an unfinished recipe.</summary>
    private static readonly TimeSpan KeepUnused = TimeSpan.FromDays(7);

    private DateTime UtcNow => timeProvider.GetUtcNow().UtcDateTime;

    public async Task RunIfDueAsync(CancellationToken cancellationToken)
    {
        if (!await backups.GetBlobClient(BackupName(UtcNow)).ExistsAsync(cancellationToken))
        {
            await DeleteUnusedPhotosAsync(cancellationToken);
            await BackUpAsync(cancellationToken);
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<StreetPositions>().FindAsync(save: true, cancellationToken, PositionsPerNight);
        }
    }

    internal async Task<string> BackUpAsync(CancellationToken cancellationToken)
    {
        var name = BackupName(UtcNow);
        using var file = new MemoryStream();
        await using (var zip = new GZipStream(file, CompressionLevel.Optimal, leaveOpen: true))
        await using (var writer = new StreamWriter(zip))
        {
            foreach (var table in Tables.All.Except([Tables.ReadModels]))
            {
                await foreach (var row in storage.Client(table).QueryAsync<TableEntity>(cancellationToken: cancellationToken))
                {
                    var columns = row.Where(column => column.Key.StartsWith("Json", StringComparison.Ordinal))
                        .ToDictionary(column => column.Key, column => (string)column.Value);
                    await writer.WriteLineAsync(JsonSerializer.Serialize(new BackupLine(table, row.PartitionKey, row.RowKey, columns)));
                }
            }
        }

        file.Position = 0;
        await backups.GetBlobClient(name).UploadAsync(file, overwrite: true, cancellationToken);

        var oldest = BackupName(UtcNow.AddDays(-DaysToKeepBackups));
        await foreach (var blob in backups.GetBlobsAsync(BlobTraits.None, BlobStates.None, null, cancellationToken))
        {
            if (string.CompareOrdinal(blob.Name, oldest) < 0)
            {
                await backups.DeleteBlobIfExistsAsync(blob.Name, cancellationToken: cancellationToken);
            }
        }

        return name;
    }

    /// <summary>Puts back rows that are missing, except of people who deleted their account since. Rows that exist stay as they are. Returns how many were added.</summary>
    internal async Task<int> RestoreAsync(string name, CancellationToken cancellationToken)
    {
        await using var file = await backups.GetBlobClient(name).OpenReadAsync(cancellationToken: cancellationToken);
        await using var zip = new GZipStream(file, CompressionMode.Decompress);
        using var reader = new StreamReader(zip);
        var lines = new List<BackupLine>();
        while (await reader.ReadLineAsync(cancellationToken) is { } text)
        {
            lines.Add(JsonSerializer.Deserialize<BackupLine>(text)!);
        }

        var deleted = await deletedAccounts.GetIdsAsync(cancellationToken);
        deleted.UnionWith(lines.Where(line => line.Table == Tables.Moderation && line.Partition == DeletedAccounts.Partition)
            .Select(line => line.Key));
        var added = 0;
        foreach (var line in lines.Where(line => !IsOf(line, deleted)))
        {
            var row = new TableEntity(line.Partition, line.Key);
            foreach (var (column, value) in line.Columns)
            {
                row[column] = value;
            }

            var table = storage.Client(line.Table);
            if (!(await table.GetEntityIfExistsAsync<TableEntity>(line.Partition, line.Key, [], cancellationToken)).HasValue)
            {
                await table.AddEntityAsync(row, cancellationToken);
                added++;
            }
        }

        return added;
    }

    internal async Task DeleteUnusedPhotosAsync(CancellationToken cancellationToken)
    {
        // "photo_" to "photo`" is every key that starts with "photo_".
        var filter = TableClient.CreateQueryFilter($"RowKey ge {Members.PhotoPrefix} and RowKey lt {"photo`"}");
        var owners = new HashSet<Guid>();
        await foreach (var row in storage.Client(Tables.Members).QueryAsync<TableEntity>(filter, cancellationToken: cancellationToken))
        {
            if (IsUnused(TableStorage.ToRow<Photo>(row).Value))
            {
                owners.Add(Guid.Parse(row.PartitionKey));
            }
        }

        foreach (var owner in owners)
        {
            var deleted = await TableStorage.RetryAsync(
                async () =>
                {
                    var member = await members.LoadAsync(owner, cancellationToken);
                    var unused = member?.Photos.Values.Where(IsUnused).Select(photo => photo.Id).ToList() ?? [];
                    if (unused.Count > 0)
                    {
                        await members.SaveAsync(
                            member!,
                            member!.State,
                            unused.ConvertAll(id => Change.Delete(Members.PhotoKey(id))),
                            cupsChanged: false,
                            cancellationToken);
                    }

                    return unused;
                },
                cancellationToken);
            await photoFiles.DeleteAsync(deleted, cancellationToken);
        }
    }

    private bool IsUnused(Photo photo) => photo.UsedBy is null && photo.CreatedAt < UtcNow - KeepUnused;

    /// <summary>Whether it is a row of one of these people, or leads to one.</summary>
    private static bool IsOf(BackupLine line, HashSet<string> people) =>
        (line.Table == Tables.Members && people.Contains(line.Partition))
        || ((line.Table == Tables.Lookups || (line.Table == Tables.Moderation && line.Partition == Reports.Partition))
            && line.Columns.Values.Any(json => people.Any(id => json.Contains(id, StringComparison.OrdinalIgnoreCase))));

    private static string BackupName(DateTime day) => $"{day:yyyy-MM-dd}.jsonl.gz";

    private sealed record BackupLine(string Table, string Partition, string Key, Dictionary<string, string> Columns);
}
