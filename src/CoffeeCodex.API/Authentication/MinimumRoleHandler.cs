using CoffeeCodex.Application.Profiles;
using CoffeeCodex.Domain.Profiles;
using Microsoft.AspNetCore.Authorization;

namespace CoffeeCodex.API.Authentication;

internal sealed record MinimumRoleRequirement(ProfileRole Role) : IAuthorizationRequirement;

/// <summary>Roles live in our database, so a role change applies to the very next request.</summary>
internal sealed class MinimumRoleHandler(IProfileRepository profiles) : AuthorizationHandler<MinimumRoleRequirement>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        MinimumRoleRequirement requirement)
    {
        if (context.User.GetSubject() is not { Length: > 0 } subject)
        {
            return;
        }

        var profile = await profiles.FindBySubjectAsync(subject, CancellationToken.None);
        if (profile is not null && profile.Role >= requirement.Role)
        {
            context.Succeed(requirement);
        }
    }
}
