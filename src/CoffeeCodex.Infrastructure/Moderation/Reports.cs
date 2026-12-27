using CoffeeCodex.Domain.Moderation;
using CoffeeCodex.Infrastructure.Storage;

namespace CoffeeCodex.Infrastructure.Moderation;

/// <summary>Reports that wait for a moderator, at most one from each person about each thing.</summary>
internal sealed class Reports(TableStorage storage)
{
    public const string Partition = "report";

    public Task SaveAsync(Report report, CancellationToken cancellationToken) =>
        storage.SaveAsync(Tables.Moderation, Partition, [Change.Put(Key(report), report)], cancellationToken);

    public async Task<List<Report>> GetOpenAsync(CancellationToken cancellationToken) =>
        (await storage.ListAsync(Tables.Moderation, Partition, cancellationToken))
            .ConvertAll(row => TableStorage.ToRow<Report>(row).Value);

    public async Task CloseAsync(IEnumerable<Report> reports, CancellationToken cancellationToken)
    {
        foreach (var report in reports)
        {
            await storage.DeleteAsync(Tables.Moderation, Partition, Key(report), cancellationToken);
        }
    }

    private static string Key(Report report) => $"{report.Target}_{report.TargetId:D}_{report.ReporterId:D}";
}
