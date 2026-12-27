using CoffeeCodex.Domain.Moderation;
using CoffeeCodex.Domain.Profiles;
using CoffeeCodex.Shared.Pagination;

namespace CoffeeCodex.Application.Profiles;

public sealed record ProfileDto(
    Guid Id,
    string Handle,
    string DisplayName,
    string? AvatarUrl,
    ProfileRole Role,
    bool IsPrivate,
    DateTime CreatedAt)
{
    /// <summary>Whether this person's scores count toward ratings.</summary>
    public ProfileStanding Standing { get; init; }

    public static ProfileDto From(Profile profile) => new(
        profile.Id,
        profile.Handle,
        profile.DisplayName,
        profile.AvatarUrl,
        profile.Role,
        profile.IsPrivate,
        profile.CreatedAt)
    {
        Standing = profile.GetStanding(),
    };
}

/// <summary>What the sign-in provider holds.</summary>
/// <param name="ConfirmedEmail">Null when nobody has shown that they can read mail sent to it.</param>
public sealed record IdentityProfile(string? Name, string? PictureUrl, string? ConfirmedEmail = null);

/// <param name="Key">The same for every way to write one address.</param>
public sealed record EmailIdentity(string Key, bool IsThrowaway);

public interface IEmailReader
{
    /// <summary>Returns null when it is not an email address.</summary>
    EmailIdentity? Read(string? email);
}

public sealed record UpdateProfileCommand(string Handle, string DisplayName, bool IsPrivate);

public enum LeaveOutResult
{
    Changed,
    NotFound,
    NotAMember,
}

public enum ChangeRoleResult
{
    Changed,
    NotFound,
    OwnRole,
}

public interface IIdentityProfileReader
{
    /// <summary>Returns null when the provider cannot be reached.</summary>
    Task<IdentityProfile?> GetAsync(string accessToken, CancellationToken cancellationToken);
}

public interface IProfileRepository
{
    Task<Profile?> FindBySubjectAsync(string subject, CancellationToken cancellationToken);

    Task<Profile?> FindByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> IsHandleTakenAsync(string handle, CancellationToken cancellationToken);

    /// <summary>Newest first. A page past the end gives the last one.</summary>
    Task<PagedResponse<ProfileDto>> SearchAsync(string? search, int page, int pageSize, CancellationToken cancellationToken);

    Task<Profile?> FindByEmailAsync(string emailKey, CancellationToken cancellationToken);

    /// <summary>Lets one more way to sign in lead to this profile. Does nothing when it already leads to one.</summary>
    Task LinkSignInAsync(string subject, Guid profileId, CancellationToken cancellationToken);

    /// <summary>Returns false when the address belongs to another profile.</summary>
    Task<bool> TryTakeEmailAsync(string emailKey, Guid profileId, CancellationToken cancellationToken);

    /// <summary>Returns false when another request already took the subject, handle or email address.</summary>
    Task<bool> TryAddAsync(Profile profile, CancellationToken cancellationToken);

    void AddLogEntry(ModerationLogEntry entry);

    /// <summary>Returns false when the new handle was taken in the meantime.</summary>
    Task<bool> TrySaveAsync(CancellationToken cancellationToken);
}
