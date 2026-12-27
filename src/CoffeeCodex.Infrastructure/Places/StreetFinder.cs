using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CoffeeCodex.Infrastructure.Places;

/// <summary>Asks OpenStreetMap which street a position is on. Its free service allows one question a second.</summary>
internal sealed class StreetFinder(HttpClient http, TimeProvider clock)
{
    private static readonly SemaphoreSlim OneAtATime = new(1, 1);
    private static DateTimeOffset _nextAt;

    /// <summary>Such as "Jalan Telawi 3, 59100, Kuala Lumpur". Null when there is no quick answer.</summary>
    public async Task<string?> FindAsync(double latitude, double longitude, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(TimeSpan.FromSeconds(3));
        try
        {
            await OneAtATime.WaitAsync(limit.Token);
            try
            {
                if (_nextAt - clock.GetUtcNow() is { Ticks: > 0 } wait)
                {
                    await Task.Delay(wait, clock, limit.Token);
                }

                _nextAt = clock.GetUtcNow().AddSeconds(1);
                var answer = await http.GetFromJsonAsync<Answer>(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"https://nominatim.openstreetmap.org/reverse?format=jsonv2&zoom=18&accept-language=en&lat={latitude}&lon={longitude}"),
                    limit.Token);

                // No building number: the nearest building can be a neighbour.
                return answer?.Address is { Road.Length: > 0 } found
                    ? string.Join(", ", new[] { found.Road, found.Postcode, found.City ?? found.Town }.Where(part => part is not null))
                    : null;
            }
            finally
            {
                OneAtATime.Release();
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return null;
        }
    }

    private sealed record Answer([property: JsonPropertyName("address")] Parts? Address);

    private sealed record Parts(
        [property: JsonPropertyName("road")] string? Road,
        [property: JsonPropertyName("postcode")] string? Postcode,
        [property: JsonPropertyName("city")] string? City,
        [property: JsonPropertyName("town")] string? Town);
}
