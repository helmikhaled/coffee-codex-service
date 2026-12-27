using Azure.Data.Tables;
using Azure.Identity;
using Azure.Storage.Blobs;
using Azure.Storage.Queues;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CoffeeCodex.Infrastructure.Storage;

/// <param name="prefix">Lets each test run have its own tables.</param>
internal sealed class StorageNames(string? prefix)
{
    public string Table(string name) => $"{prefix}{name}";

    public string Blobs(string name) => $"{prefix}{name}";
}

public static class StorageSetup
{
    internal const string PhotoContainer = "photos";
    internal const string BackupContainer = "backups";
    private const string ChangesQueue = "member-changes";

    internal static void AddStorage(this IServiceCollection services, IConfiguration configuration)
    {
        var account = configuration["Storage:Account"];
        var connectionString = configuration["Storage:ConnectionString"];
        var names = new StorageNames(configuration["Storage:Prefix"]);
        services.AddSingleton(names);

        if (!string.IsNullOrWhiteSpace(account))
        {
            // Signs in as the app itself, or as the developer, so there is no key to keep.
            var credential = new DefaultAzureCredential();
            services.AddSingleton(new TableServiceClient(new Uri($"https://{account}.table.core.windows.net"), credential));
            services.AddSingleton(new BlobServiceClient(new Uri($"https://{account}.blob.core.windows.net"), credential));
            services.AddSingleton(new QueueServiceClient(new Uri($"https://{account}.queue.core.windows.net"), credential));
        }
        else if (!string.IsNullOrWhiteSpace(connectionString))
        {
            services.AddSingleton(new TableServiceClient(connectionString));
            services.AddSingleton(new BlobServiceClient(connectionString));
            services.AddSingleton(new QueueServiceClient(connectionString));
        }
        else
        {
            throw new InvalidOperationException("Set 'Storage:Account', or 'Storage:ConnectionString' for local storage.");
        }

        services.AddSingleton(provider => provider.GetRequiredService<QueueServiceClient>().GetQueueClient(names.Blobs(ChangesQueue)));
        services.AddKeyedSingleton(PhotoContainer, (provider, _) =>
            provider.GetRequiredService<BlobServiceClient>().GetBlobContainerClient(names.Blobs(PhotoContainer)));
        services.AddKeyedSingleton(BackupContainer, (provider, _) =>
            provider.GetRequiredService<BlobServiceClient>().GetBlobContainerClient(names.Blobs(BackupContainer)));
        services.AddSingleton<TableStorage>();
        services.AddSingleton<Catalogue>();
        services.AddSingleton<Members>();
    }

    /// <summary>Creates the tables, containers and queue that are not there yet.</summary>
    public static async Task InitializeStorageAsync(this IServiceProvider services)
    {
        var storage = services.GetRequiredService<TableStorage>();
        await Task.WhenAll(
        [
            .. Tables.All.Select(table => (Task)storage.Client(table).CreateIfNotExistsAsync()),
            services.GetRequiredService<QueueClient>().CreateIfNotExistsAsync(),
            services.GetRequiredKeyedService<BlobContainerClient>(PhotoContainer).CreateIfNotExistsAsync(),
            services.GetRequiredKeyedService<BlobContainerClient>(BackupContainer).CreateIfNotExistsAsync(),
        ]);
    }
}
