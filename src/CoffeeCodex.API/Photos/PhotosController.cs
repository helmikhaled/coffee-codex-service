using CoffeeCodex.API.Authentication;
using CoffeeCodex.API.Profiles;
using CoffeeCodex.Application.Photos;
using CoffeeCodex.Domain.Photos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CoffeeCodex.API.Photos;

public sealed record AddedPhoto(Guid Id);

/// <summary>Photos that members upload. The request body is the image itself.</summary>
[ApiController]
[Authorize]
[Refusals]
public sealed class PhotosController(IPhotoService photos, SignedInMember member) : ControllerBase
{
    /// <summary>Room for the service to say that a photo is slightly too big.</summary>
    private const int MaxRequestBytes = Photo.MaxBytes + 1000;

    [HttpGet("/photos/{id:guid}")]
    [AllowAnonymous]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken) =>
        Show(await photos.GetPublicAsync(id, cancellationToken), "public, max-age=86400");

    [HttpGet("/me/photos/{id:guid}")]
    public async Task<IActionResult> GetForMember(Guid id, CancellationToken cancellationToken) =>
        Show(await photos.GetForMemberAsync(User.GetSubject()!, id, cancellationToken), "private, no-store");

    [HttpPost("/me/photos")]
    [RequestSizeLimit(MaxRequestBytes)]
    public async Task<AddedPhoto> Add(CancellationToken cancellationToken) =>
        new(await photos.AddAsync(
            await member.EnsureProfileAsync(HttpContext, cancellationToken),
            await ReadBodyAsync(cancellationToken),
            cancellationToken));

    [HttpPut("/me/cups/{id:guid}/photo")]
    [RequestSizeLimit(MaxRequestBytes)]
    public async Task<AddedPhoto> SetCupPhoto(Guid id, CancellationToken cancellationToken) =>
        new(await photos.SetCupPhotoAsync(
            User.GetSubject()!,
            id,
            await ReadBodyAsync(cancellationToken),
            cancellationToken));

    [HttpDelete("/me/cups/{id:guid}/photo")]
    public async Task<IActionResult> RemoveCupPhoto(Guid id, CancellationToken cancellationToken) =>
        await photos.RemoveCupPhotoAsync(User.GetSubject()!, id, cancellationToken) ? NoContent() : NotFound();

    private async Task<byte[]> ReadBodyAsync(CancellationToken cancellationToken)
    {
        using var content = new MemoryStream();
        await Request.Body.CopyToAsync(content, cancellationToken);
        return content.ToArray();
    }

    private IActionResult Show(PhotoContent? photo, string cacheControl)
    {
        if (photo is null)
        {
            return NotFound();
        }

        Response.Headers.CacheControl = cacheControl;
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(photo.Content, photo.ContentType);
    }
}
