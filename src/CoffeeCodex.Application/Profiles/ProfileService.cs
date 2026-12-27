using CoffeeCodex.Domain.Moderation;
using CoffeeCodex.Domain.Profiles;
using CoffeeCodex.Shared.Pagination;
using FluentValidation;
using FluentValidation.Results;

namespace CoffeeCodex.Application.Profiles;

public sealed class ProfileService(
    IProfileRepository repository,
    IIdentityProfileReader identityProfileReader,
    IEmailReader emailReader,
    IValidator<UpdateProfileCommand> updateValidator,
    TimeProvider timeProvider)
{
    /// <summary>Returns the person's profile, creating it on their first visit.</summary>
    /// <param name="checkEmail">Whether to ask again for an address that was not confirmed before.</param>
    public async Task<ProfileDto> GetOrCreateAsync(
        string subject,
        string accessToken,
        bool isConfiguredAdmin,
        bool checkEmail,
        CancellationToken cancellationToken)
    {
        var profile = await repository.FindBySubjectAsync(subject, cancellationToken);
        if (profile is null)
        {
            profile = await CreateAsync(subject, accessToken, cancellationToken);
        }
        else if (checkEmail && profile.EmailKey is null)
        {
            await AddEmailAsync(profile, accessToken, cancellationToken);
        }

        if (isConfiguredAdmin && profile.Role != ProfileRole.Admin)
        {
            profile.Role = ProfileRole.Admin;
            profile.UpdatedAt = UtcNow;
            await repository.TrySaveAsync(cancellationToken);
        }

        return ProfileDto.From(profile);
    }

    public async Task<ProfileDto?> UpdateAsync(
        string subject,
        UpdateProfileCommand command,
        CancellationToken cancellationToken)
    {
        command = command with
        {
            Handle = command.Handle?.Trim().ToLowerInvariant() ?? string.Empty,
            DisplayName = command.DisplayName?.Trim() ?? string.Empty,
        };
        await updateValidator.ValidateAndThrowAsync(command, cancellationToken);

        var profile = await repository.FindBySubjectAsync(subject, cancellationToken);
        if (profile is null)
        {
            return null;
        }

        if (profile.Handle != command.Handle
            && await repository.IsHandleTakenAsync(command.Handle, cancellationToken))
        {
            throw HandleTaken();
        }

        profile.Handle = command.Handle;
        profile.DisplayName = command.DisplayName;
        profile.IsPrivate = command.IsPrivate;
        profile.UpdatedAt = UtcNow;

        return await repository.TrySaveAsync(cancellationToken) ? ProfileDto.From(profile) : throw HandleTaken();
    }

    public Task<PagedResponse<ProfileDto>> SearchAsync(
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken) =>
        repository.SearchAsync(search?.Trim(), page, pageSize, cancellationToken);

    /// <summary>The caller must already be known to be an admin.</summary>
    public async Task<ChangeRoleResult> ChangeRoleAsync(
        string actorSubject,
        Guid profileId,
        ProfileRole role,
        CancellationToken cancellationToken)
    {
        var actor = await repository.FindBySubjectAsync(actorSubject, cancellationToken)
            ?? throw new InvalidOperationException("The admin has no profile.");

        if (actor.Id == profileId)
        {
            return ChangeRoleResult.OwnRole;
        }

        var profile = await repository.FindByIdAsync(profileId, cancellationToken);
        if (profile is null)
        {
            return ChangeRoleResult.NotFound;
        }

        if (profile.Role != role)
        {
            repository.AddLogEntry(new ModerationLogEntry
            {
                ActorId = actor.Id,
                Action = "change_role",
                TargetType = "profile",
                TargetId = profile.Id,
                Note = $"{profile.Role} to {role}",
                CreatedAt = UtcNow,
            });
            profile.Role = role;
            profile.UpdatedAt = UtcNow;
            await repository.TrySaveAsync(cancellationToken);
        }

        return ChangeRoleResult.Changed;
    }

    /// <summary>Leaves a person's scores out of every rating, or lets them count again. The caller must already be known to be a moderator.</summary>
    public async Task<LeaveOutResult> LeaveOutAsync(
        string actorSubject,
        Guid profileId,
        bool isLeftOut,
        CancellationToken cancellationToken)
    {
        var actor = await repository.FindBySubjectAsync(actorSubject, cancellationToken)
            ?? throw new InvalidOperationException("The moderator has no profile.");
        var profile = await repository.FindByIdAsync(profileId, cancellationToken);
        if (profile is null)
        {
            return LeaveOutResult.NotFound;
        }

        if (profile.Role != ProfileRole.Member)
        {
            return LeaveOutResult.NotAMember;
        }

        if (profile.IsLeftOut != isLeftOut)
        {
            repository.AddLogEntry(new ModerationLogEntry
            {
                ActorId = actor.Id,
                Action = isLeftOut ? "leave_out_scores" : "count_scores",
                TargetType = "profile",
                TargetId = profile.Id,
                CreatedAt = UtcNow,
            });
            profile.IsLeftOut = isLeftOut;
            profile.UpdatedAt = UtcNow;
            await repository.TrySaveAsync(cancellationToken);
        }

        return LeaveOutResult.Changed;
    }

    private DateTime UtcNow => timeProvider.GetUtcNow().UtcDateTime;

    private async Task AddEmailAsync(Profile profile, string accessToken, CancellationToken cancellationToken)
    {
        var identity = await identityProfileReader.GetAsync(accessToken, cancellationToken);
        if (emailReader.Read(identity?.ConfirmedEmail) is { } email
            && await repository.TryTakeEmailAsync(email.Key, profile.Id, cancellationToken))
        {
            (profile.EmailKey, profile.HasThrowawayEmail) = (email.Key, email.IsThrowaway);
            await repository.TrySaveAsync(cancellationToken);
        }
    }

    private async Task<Profile> CreateAsync(string subject, string accessToken, CancellationToken cancellationToken)
    {
        var identity = await identityProfileReader.GetAsync(accessToken, cancellationToken);

        var email = emailReader.Read(identity?.ConfirmedEmail);

        // Auth0 uses the email as the name for password accounts and email codes. Never make that public.
        var name = identity?.Name?.Trim();
        var isTaster = string.IsNullOrEmpty(name) || name.Contains('@');
        var displayName = isTaster ? Handles.NewTaster() : name![..Math.Min(name!.Length, Profile.DisplayNameMaxLength)];
        var handle = Handles.FromName(displayName) ?? Handles.WithSuffix("coffee-lover");
        if (!isTaster && await repository.IsHandleTakenAsync(handle, cancellationToken))
        {
            handle = Handles.WithSuffix(handle);
        }

        for (var attempt = 0; attempt < 5; attempt++)
        {
            // Another first visit may still be saving this person: 0.1, 0.2, 0.4 and 0.8 seconds.
            if (attempt > 0)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(50 << attempt), cancellationToken);
            }

            if (email is not null && await repository.FindByEmailAsync(email.Key, cancellationToken) is { } known)
            {
                // The same person, who signed in another way before.
                await repository.LinkSignInAsync(subject, known.Id, cancellationToken);
                return known;
            }

            var now = UtcNow;
            var profile = new Profile
            {
                Auth0Subject = subject,
                Handle = handle,
                DisplayName = displayName,
                AvatarUrl = GetPicture(identity),
                EmailKey = email?.Key,
                HasThrowawayEmail = email?.IsThrowaway ?? false,
                CreatedAt = now,
                UpdatedAt = now,
            };

            if (await repository.TryAddAsync(profile, cancellationToken))
            {
                return profile;
            }

            // Two first visits at once: the other request may have created it.
            if (await repository.FindBySubjectAsync(subject, cancellationToken) is { } existing)
            {
                return existing;
            }

            displayName = isTaster ? Handles.NewTaster() : displayName;
            handle = Handles.WithSuffix(Handles.FromName(displayName) ?? "coffee-lover");
        }

        throw new InvalidOperationException("Could not create a profile.");
    }

    /// <summary>A Gravatar address holds a hash of the email, from which others can find the email.</summary>
    private static string? GetPicture(IdentityProfile? identity) =>
        identity?.PictureUrl is { Length: <= 2000 } picture
            && Uri.TryCreate(picture, UriKind.Absolute, out var address)
            && address.Host != "gravatar.com"
            && !address.Host.EndsWith(".gravatar.com", StringComparison.Ordinal)
                ? picture
                : null;

    private static ValidationException HandleTaken() =>
        new([new ValidationFailure(nameof(UpdateProfileCommand.Handle), "This handle is already taken.")]);
}
