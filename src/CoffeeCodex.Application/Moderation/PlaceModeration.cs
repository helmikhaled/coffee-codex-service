using CoffeeCodex.Domain.Places;

namespace CoffeeCodex.Application.Moderation;

/// <param name="SameAs">The place that stays, when this one is hidden because it was listed twice.</param>
public sealed record SetPlaceStatusCommand(PlaceStatus Status, Guid? SameAs);

public sealed record SetPlaceAddressCommand(string? Address);

public sealed record SetPlacePositionCommand(double Latitude, double Longitude);

/// <summary>
/// What moderators put right about a cafe. Each step goes to the moderation log, and none deletes anything.
/// The caller must already be known to be a moderator.
/// </summary>
public interface IPlaceModeration
{
    /// <summary>Shows it to everyone, marks it as closed, or hides it.</summary>
    Task SetStatusAsync(string subject, Guid id, SetPlaceStatusCommand command, CancellationToken cancellationToken);

    /// <summary>Also looks for its street on the map again. Only for a place that someone added.</summary>
    Task SetAddressAsync(string subject, Guid id, SetPlaceAddressCommand command, CancellationToken cancellationToken);

    /// <summary>From someone who stands there. Only for a place that someone added.</summary>
    Task SetPositionAsync(string subject, Guid id, SetPlacePositionCommand command, CancellationToken cancellationToken);

    /// <summary>Both places are real, so they no longer count as maybe listed twice.</summary>
    Task SetDifferentAsync(string subject, Guid id, Guid otherId, CancellationToken cancellationToken);
}
