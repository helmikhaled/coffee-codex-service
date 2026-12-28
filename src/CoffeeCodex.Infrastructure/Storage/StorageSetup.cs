using Azure.Core;
using Azure.Core.Pipeline;
using Azure.Data.Tables;
using Azure.Identity;
using Azure.Storage.Blobs;
using Azure.Storage.Queues;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CoffeeCodex.Infrastructure.Storage;

/// <param name="prefix">Lets each test run have its own tables.</param>
internal sealed class StorageNames(string? prefix, bool isReadOnly)
{
    public bool IsReadOnly => isReadOnly;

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
        var names = new StorageNames(configuration["Storage:Prefix"], IsReadOnly(configuration));
        services.AddSingleton(names);
        var (tables, blobs, queues) = (Options(new TableClientOptions()), Options(new BlobClientOptions()), Options(new QueueClientOptions()));

        if (!string.IsNullOrWhiteSpace(account))
        {
            // Signs in as the app itself, or as the developer, so there is no key to keep.
            var credential = new DefaultAzureCredential();
            services.AddSingleton(new TableServiceClient(new Uri($"https://{account}.table.core.windows.net"), credential, tables));
            services.AddSingleton(new BlobServiceClient(new Uri($"https://{account}.blob.core.windows.net"), credential, blobs));
            services.AddSingleton(new QueueServiceClient(new Uri($"https://{account}.queue.core.windows.net"), credential, queues));
        }
        else if (!string.IsNullOrWhiteSpace(connectionString))
        {
            services.AddSingleton(new TableServiceClient(connectionString, tables));
            services.AddSingleton(new BlobServiceClient(connectionString, blobs));
            services.AddSingleton(new QueueServiceClient(connectionString, queues));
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

        T Options<T>(T options)
            where T : ClientOptions
        {
            if (names.IsReadOnly)
            {
                options.AddPolicy(new ReadOnlyStorage(), HttpPipelinePosition.PerCall);
            }

            return options;
        }
    }

    internal static bool IsReadOnly(IConfiguration configuration) => configuration["Storage:ReadOnly"] == "true";

    /// <summary>Creates the tables, containers and queue that are not there yet.</summary>
    public static async Task InitializeStorageAsync(this IServiceProvider services)
    {
        if (services.GetRequiredService<StorageNames>().IsReadOnly)
        {
            return;
        }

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
