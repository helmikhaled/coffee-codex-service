namespace CoffeeCodex.Domain.Profiles;

/// <summary>A signed-in person. Passwords and email addresses stay in Auth0.</summary>
public sealed class Profile
{
    public const int HandleMinLength = 3;
    public const int HandleMaxLength = 30;
    public const int DisplayNameMaxLength = 60;

    public Guid Id { get; init; } = Guid.NewGuid();

    public required string Auth0Subject { get; init; }

    public required string Handle { get; set; }

    public required string DisplayName { get; set; }

    public string? AvatarUrl { get; set; }

    public ProfileRole Role { get; set; } = ProfileRole.Member;

    public bool IsPrivate { get; set; }

    /// <summary>A fingerprint of the confirmed email address, so that one address is one person. The address cannot be read from it.</summary>
    public string? EmailKey { get; set; }

    public bool HasThrowawayEmail { get; set; }

    /// <summary>A moderator left this person's scores out.</summary>
    public bool IsLeftOut { get; set; }

    public DateTime CreatedAt { get; init; }

    public DateTime UpdatedAt { get; set; }

    public ProfileStanding GetStanding() => this switch
    {
        { IsLeftOut: true } => ProfileStanding.LeftOut,
        { EmailKey: null } => ProfileStanding.NeedsEmail,
        { HasThrowawayEmail: true } => ProfileStanding.ThrowawayEmail,
        _ => ProfileStanding.Counts,
    };
}
