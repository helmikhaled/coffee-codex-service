using CoffeeCodex.API.Authentication;
using CoffeeCodex.Application.Profiles;
using Microsoft.Extensions.Options;

namespace CoffeeCodex.API.Profiles;

/// <summary>A new member can save something before their first GET /me has finished creating the profile.</summary>
public sealed class SignedInMember(ProfileService profiles, IOptions<Auth0Settings> auth0Settings)
{
    /// <summary>Returns the subject of a profile that exists.</summary>
    public async Task<string> EnsureProfileAsync(HttpContext context, CancellationToken cancellationToken)
    {
        var subject = context.User.GetSubject()!;
        await profiles.GetOrCreateAsync(
            subject,
            context.Request.Headers.Authorization.ToString().Split(' ', 2)[^1],
            auth0Settings.Value.AdminSubjects.Contains(subject, StringComparer.Ordinal),
            checkEmail: false,
            cancellationToken);
        return subject;
    }
}
