using System.Net;

namespace CoffeeCodex.RecipeListing.Tests.Infrastructure;

/// <summary>Answers instead of OpenStreetMap, so that no test asks the real one.</summary>
internal sealed class FakeMap : HttpMessageHandler
{
    /// <summary>What Jalan Telawi 3 looks like on the map: 2 parts, and a bus stop with its name.</summary>
    public const string Telawi = """
        [{"category":"highway","boundingbox":["3.1306","3.1314","101.6705","101.6712"]},
         {"category":"highway","boundingbox":["3.1312","3.1322","101.6702","101.6716"]},
         {"category":"shop","boundingbox":["3.2","3.3","101.7","101.8"]}]
        """;

    /// <summary>Null when it is down.</summary>
    public string? Answer { get; set; }

    public List<string> Asked { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        lock (Asked)
        {
            Asked.Add(Uri.UnescapeDataString(request.RequestUri!.AbsoluteUri));
        }

        return Task.FromResult(Answer is null
            ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Answer, null, "application/json") });
    }
}
