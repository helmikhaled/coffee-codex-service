using CoffeeCodex.Domain.Profiles;
using Microsoft.AspNetCore.Authorization;

namespace CoffeeCodex.API.Authentication;

internal static class AuthorizationServiceCollectionExtensions
{
    public static IServiceCollection AddRoleAuthorization(this IServiceCollection services)
    {
        services.AddScoped<IAuthorizationHandler, MinimumRoleHandler>();
        services.AddAuthorization(options =>
        {
            options.AddPolicy(AuthorizationPolicyNames.AdminOnly, policy => policy
                .RequireAuthenticatedUser()
                .AddRequirements(new MinimumRoleRequirement(ProfileRole.Admin)));
            options.AddPolicy(AuthorizationPolicyNames.ModeratorOrAdmin, policy => policy
                .RequireAuthenticatedUser()
                .AddRequirements(new MinimumRoleRequirement(ProfileRole.Moderator)));
        });

        return services;
    }
}
