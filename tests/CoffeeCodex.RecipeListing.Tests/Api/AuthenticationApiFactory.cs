using CoffeeCodex.Application.Profiles;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace CoffeeCodex.RecipeListing.Tests.Api;

public sealed class AuthenticationApiFactory : RecipeListingApiFactory
{
    internal FakeIdentityProfileReader Identity { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);

        builder.ConfigureAppConfiguration((_, configurationBuilder) =>
        {
            configurationBuilder.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Auth0:Domain"] = AuthTestTokenFactory.Issuer,
                ["Auth0:Audience"] = AuthTestTokenFactory.Audience,
                ["Auth0:AdminSubjects:0"] = AuthTestTokenFactory.AdminSubject,
            });
        });

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IIdentityProfileReader>();
            services.AddSingleton<IIdentityProfileReader>(Identity);

            services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
            {
                options.Authority = null;
                options.MetadataAddress = null;
                options.RequireHttpsMetadata = false;
                options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(
                    new OpenIdConnectConfiguration
                    {
                        Issuer = AuthTestTokenFactory.Issuer,
                    });
                options.TokenValidationParameters.ValidIssuer = AuthTestTokenFactory.Issuer;
                options.TokenValidationParameters.ValidAudience = AuthTestTokenFactory.Audience;
                options.TokenValidationParameters.IssuerSigningKey = AuthTestTokenFactory.ValidationKey;
            });
        });
    }
}

internal sealed class FakeIdentityProfileReader : IIdentityProfileReader
{
    public IdentityProfile? Profile { get; set; } = new("Test Person", null);

    public Task<IdentityProfile?> GetAsync(string accessToken, CancellationToken cancellationToken) =>
        Task.FromResult(Profile);
}
