using System.Globalization;
using CoffeeCodex.Application;
using CoffeeCodex.Application.Moderation;
using CoffeeCodex.Application.Places;
using CoffeeCodex.Domain.Moderation;
using CoffeeCodex.Domain.Places;
using CoffeeCodex.Infrastructure.Places;
using CoffeeCodex.Infrastructure.Storage;

namespace CoffeeCodex.Infrastructure.Moderation;

internal sealed class PlaceModeration(
    Members members,
    Catalogue catalogue,
    ModerationLog moderationLog,
    StreetFinder streets,
    TimeProvider timeProvider) : IPlaceModeration
{
    private const int AddressMaxLength = 500;

    private DateTime UtcNow => timeProvider.GetUtcNow().UtcDateTime;

    public async Task SetStatusAsync(string subject, Guid id, SetPlaceStatusCommand command, CancellationToken cancellationToken)
    {
        if (command.Status is not (PlaceStatus.Active or PlaceStatus.Closed or PlaceStatus.Hidden) || command.SameAs == id)
        {
            throw new RefusedException(RefusalReason.Invalid, "Show the cafe, mark it as closed, or hide it.");
        }

        // Two moderators may each keep another one of a pair, and then none would be left.
        if (command.SameAs is { } keptId
            && (await FindAsync(keptId, cancellationToken)).Status is not (PlaceStatus.Active or PlaceStatus.Pending))
        {
            throw new RefusedException(RefusalReason.Changed, "The other cafe is no longer shown. Look at both again.");
        }

        var place = await FindAsync(id, cancellationToken);
        var note = $"{place.Status} to {command.Status}{(command.SameAs is { } same ? $", same as {same}" : null)}";
        await ChangeAsync(subject, id, "place.status", note, place => place.Status = command.Status, cancellationToken);
    }

    public async Task<AddressCheckDto> CheckAddressAsync(Guid id, CheckAddressCommand command, CancellationToken cancellationToken)
    {
        var address = ReadAddress(command.Address);
        var place = await FindAddedAsync(id, cancellationToken);
        var found = await streets.LookUpAsync(place.Name, address, place.AreaSlug, cancellationToken);
        return new AddressCheckDto(found.Middle?.Latitude, found.Middle?.Longitude, found.Name, found.Unknown, found.TooLong, found.HasAnswer);
    }

    public async Task SetAddressAsync(string subject, Guid id, SetPlaceAddressCommand command, CancellationToken cancellationToken)
    {
        var address = ReadAddress(command.Address);
        (double Latitude, double Longitude)? street = command is { Latitude: { } latitude, Longitude: { } longitude }
            ? ReadPosition(latitude, longitude)
            : null;
        var place = await FindAddedAsync(id, cancellationToken);
        await ChangeAsync(
            subject,
            id,
            "place.address",
            $"Was: {place.Address ?? "none"}",
            place =>
            {
                place.Address = address;

                // The exact position does not come from the address, so it stays.
                if (place.Latitude is null || place.IsStreetPosition)
                {
                    (place.Latitude, place.Longitude, place.IsStreetPosition) = (street?.Latitude, street?.Longitude, street is not null);
                }
            },
            cancellationToken);
    }

    public async Task SetPositionAsync(string subject, Guid id, SetPlacePositionCommand command, CancellationToken cancellationToken)
    {
        var position = ReadPosition(command.Latitude, command.Longitude);
        var place = await FindAddedAsync(id, cancellationToken);
        await ChangeAsync(
            subject,
            id,
            "place.position",
            place is { Latitude: { } earlierLatitude, Longitude: { } earlierLongitude }
                ? string.Create(CultureInfo.InvariantCulture, $"Was: {earlierLatitude:F5}, {earlierLongitude:F5}")
                : "Was: none",
            place => (place.Latitude, place.Longitude, place.IsStreetPosition, place.IsTypedPosition) =
                (position.Latitude, position.Longitude, false, command.IsTyped),
            cancellationToken);
    }

    public async Task SetDifferentAsync(string subject, Guid id, Guid otherId, CancellationToken cancellationToken)
    {
        await FindAsync(id, cancellationToken);
        await FindAsync(otherId, cancellationToken);
        if (id == otherId)
        {
            throw new RefusedException(RefusalReason.Invalid, "Choose two cafes.");
        }

        await ChangeAsync(
            subject,
            id,
            "place.different",
            $"Not the same as {otherId}",
            place => place.DifferentFrom = [.. place.DifferentFrom.Append(otherId).Distinct()],
            cancellationToken);
    }

    private static string ReadAddress(string? typed) =>
        typed?.Trim() is { Length: > 0 and <= AddressMaxLength } address && !KlangValley.IsOutside(null, null, address)
            ? address
            : throw new RefusedException(RefusalReason.Invalid, "Give an address in Klang Valley.");

    private static (double Latitude, double Longitude) ReadPosition(double latitude, double longitude) =>
        double.IsFinite(latitude) && double.IsFinite(longitude) && !KlangValley.IsOutside(latitude, longitude, null)
            ? (latitude, longitude)
            : throw new RefusedException(RefusalReason.Invalid, "This spot is not in Klang Valley.");

    private async Task<Place> FindAsync(Guid id, CancellationToken cancellationToken) =>
        (await catalogue.Places.RefreshAsync(cancellationToken)).GetValueOrDefault(id)?.Value
            ?? throw new RefusedException(RefusalReason.NotFound, "This cafe is not available.");

    private async Task<Place> FindAddedAsync(Guid id, CancellationToken cancellationToken) =>
        await FindAsync(id, cancellationToken) is { OsmId: null } place
            ? place
            : throw new RefusedException(RefusalReason.Invalid, "This cafe follows OpenStreetMap. Correct it there.");

    private async Task ChangeAsync(
        string subject,
        Guid id,
        string action,
        string note,
        Action<Place> change,
        CancellationToken cancellationToken)
    {
        var moderator = (await members.LoadAsync(subject, cancellationToken)).Profile;
        var now = UtcNow;
        var takeBack = await moderationLog.AddAsync(
            new ModerationLogEntry
            {
                ActorId = moderator.Id,
                Action = action,
                TargetType = "place",
                TargetId = id,
                Note = note,
                CreatedAt = now,
            },
            cancellationToken);
        try
        {
            await catalogue.ChangePlaceAsync(
                id,
                place =>
                {
                    change(place);
                    place.UpdatedAt = now;
                    return Task.FromResult(true);
                },
                cancellationToken);
        }
        catch
        {
            await takeBack();
            throw;
        }
    }
}
