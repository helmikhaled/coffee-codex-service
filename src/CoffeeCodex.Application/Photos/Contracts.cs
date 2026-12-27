namespace CoffeeCodex.Application.Photos;

public sealed record PhotoContent(byte[] Content, string ContentType);

/// <summary>Photos that members upload. The app makes them small before it sends them.</summary>
public interface IPhotoService
{
    /// <summary>Keeps a photo for a recipe that is being written. Returns its id.</summary>
    Task<Guid> AddAsync(string subject, byte[] content, CancellationToken cancellationToken);

    /// <summary>Replaces the cup's photo. Returns the new id.</summary>
    Task<Guid> SetCupPhotoAsync(string subject, Guid cupId, byte[] content, CancellationToken cancellationToken);

    /// <summary>Returns false when the cup is not this person's.</summary>
    Task<bool> RemoveCupPhotoAsync(string subject, Guid cupId, CancellationToken cancellationToken);

    /// <summary>Only approved photos of live recipes.</summary>
    Task<PhotoContent?> GetPublicAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>For its owner, and for moderators when it is on a recipe.</summary>
    Task<PhotoContent?> GetForMemberAsync(string subject, Guid id, CancellationToken cancellationToken);
}
