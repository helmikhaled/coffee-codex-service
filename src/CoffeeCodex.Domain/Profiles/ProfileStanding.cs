namespace CoffeeCodex.Domain.Profiles;

/// <summary>Whether a person's scores count toward ratings, and if not, why.</summary>
public enum ProfileStanding
{
    /// <summary>We do not know a confirmed email address of this person. It starts to count once they open the link that Auth0 sent them.</summary>
    NeedsEmail = 0,

    Counts = 1,

    /// <summary>The address is from a service for addresses that people throw away.</summary>
    ThrowawayEmail = 2,

    /// <summary>A moderator left this person's scores out.</summary>
    LeftOut = 3,
}
