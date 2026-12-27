using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using CoffeeCodex.Application.Photos;
using CoffeeCodex.Infrastructure.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace CoffeeCodex.Infrastructure.Photos;

/// <summary>The images themselves, in a private container. The API decides who may see which.</summary>
internal sealed class PhotoFiles([FromKeyedServices(StorageSetup.PhotoContainer)] BlobContainerClient container)
{
    public Task SaveAsync(Guid id, byte[] content, string contentType, CancellationToken cancellationToken) =>
        container.GetBlobClient(Catalogue.Key(id)).UploadAsync(
            new BinaryData(content),
            new BlobUploadOptions { HttpHeaders = new BlobHttpHeaders { ContentType = contentType } },
            cancellationToken);

    public async Task<PhotoContent?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            var blob = await container.GetBlobClient(Catalogue.Key(id)).DownloadContentAsync(cancellationToken);
            return new PhotoContent(blob.Value.Content.ToArray(), blob.Value.Details.ContentType);
        }
        catch (RequestFailedException exception) when (exception.Status == 404)
        {
            return null;
        }
    }

    /// <summary>Call after saving what used them.</summary>
    public Task DeleteAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken) =>
        Task.WhenAll(ids.Select(id => container.DeleteBlobIfExistsAsync(Catalogue.Key(id), cancellationToken: cancellationToken)));
}
