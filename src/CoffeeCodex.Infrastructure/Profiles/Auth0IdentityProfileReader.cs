using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using CoffeeCodex.Application.Profiles;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace CoffeeCodex.Infrastructure.Profiles;

/// <summary>Reads the signed-in person's name, picture and email address from Auth0 with their own access token.</summary>
internal sealed class Auth0IdentityProfileReader(
    HttpClient httpClient,
    IConfiguration configuration,
    ILogger<Auth0IdentityProfileReader> logger) : IIdentityProfileReader
{
    public async Task<IdentityProfile?> GetAsync(string accessToken, CancellationToken cancellationToken)
    {
        var domain = (configuration["Auth0:Domain"] ?? string.Empty).Trim().TrimEnd('/');
        if (!domain.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            domain = $"https://{domain}";
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"{domain}/userinfo");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            using var response = await httpClient.SendAsync(request, cancellationToken);
            response.EnsureSuccessStatusCode();
            var userInfo = await response.Content.ReadFromJsonAsync<UserInfo>(cancellationToken);

            return new IdentityProfile(userInfo?.Name, userInfo?.Picture, userInfo?.IsEmailVerified == true ? userInfo.Email : null);
        }
        catch (Exception exception)
            when (exception is HttpRequestException or JsonException
                || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            // The person can still sign in; they get a default name they can change.
            logger.LogWarning(exception, "Could not read the name and picture from Auth0.");
            return null;
        }
    }

    private sealed record UserInfo(
        string? Name,
        string? Picture,
        string? Email,
        [property: JsonPropertyName("email_verified")] bool? IsEmailVerified);
}
