using CoffeeCodex.Domain.Places;

namespace CoffeeCodex.Application.Moderation;

/// <param name="SameAs">The place that stays, when this one is hidden because it was listed twice.</param>
public sealed record SetPlaceStatusCommand(PlaceStatus Status, Guid? SameAs);

/// <param name="Latitude">The middle of its street, as <see cref="AddressCheckDto"/> gave it and the moderator saw it on a map. Null when that was wrong.</param>
public sealed record SetPlaceAddressCommand(string? Address, double? Latitude, double? Longitude);

/// <param name="IsTyped">Not from someone who stands there.</param>
public sealed record SetPlacePositionCommand(double Latitude, double Longitude, bool IsTyped);

public sealed record CheckAddressCommand(string? Address);

/// <summary>What the map makes of an address.</summary>
/// <param name="Latitude">The middle of the street or building. Null when nothing was found.</param>
/// <param name="Found">Its name, as it was looked for.</param>
/// <param name="Unknown">Names that the map does not have in that area.</param>
/// <param name="TooLong">Streets that are on the map, but whose middle says too little.</param>
/// <param name="HasAnswer">False when the map did not answer in time, so trying again can help.</param>
public sealed record AddressCheckDto(
    double? Latitude,
    double? Longitude,
    string? Found,
    IReadOnlyList<string> Unknown,
    IReadOnlyList<string> TooLong,
    bool HasAnswer);

/// <summary>
/// What moderators put right about a cafe. Each step goes to the moderation log, and none deletes anything.
/// The caller must already be known to be a moderator.
/// </summary>
public interface IPlaceModeration
{
    /// <summary>Shows it to everyone, marks it as closed, or hides it.</summary>
    Task SetStatusAsync(string subject, Guid id, SetPlaceStatusCommand command, CancellationToken cancellationToken);

    /// <summary>Looks for its street or building on the map, and saves nothing.</summary>
    Task<AddressCheckDto> CheckAddressAsync(Guid id, CheckAddressCommand command, CancellationToken cancellationToken);

    /// <summary>Only for a place that someone added.</summary>
    Task SetAddressAsync(string subject, Guid id, SetPlaceAddressCommand command, CancellationToken cancellationToken);

    /// <summary>The exact position. Only for a place that someone added.</summary>
    Task SetPositionAsync(string subject, Guid id, SetPlacePositionCommand command, CancellationToken cancellationToken);

    /// <summary>Both places are real, so they no longer count as maybe listed twice.</summary>
    Task SetDifferentAsync(string subject, Guid id, Guid otherId, CancellationToken cancellationToken);
}
