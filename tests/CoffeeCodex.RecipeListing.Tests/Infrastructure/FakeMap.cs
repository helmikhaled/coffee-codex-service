using System.Net;

namespace CoffeeCodex.RecipeListing.Tests.Infrastructure;

/// <summary>Answers instead of OpenStreetMap, so that no test asks the real one.</summary>
internal sealed class FakeMap : HttpMessageHandler
{
    /// <summary>What Jalan Telawi 3 looks like on the map: 2 parts, and a bus stop with its name.</summary>
    public const string Telawi = """
        [{"category":"highway","name":"Jalan Telawi 3","boundingbox":["3.1306","3.1314","101.6705","101.6712"]},
         {"category":"highway","name":"Jalan Telawi 3","boundingbox":["3.1312","3.1322","101.6702","101.6716"]},
         {"category":"highway","name":"Jalan Telawi 2","boundingbox":["3.1","3.11","101.67","101.68"]},
         {"category":"shop","name":"Jalan Telawi 3","boundingbox":["3.2","3.3","101.7","101.8"]}]
        """;

    /// <summary>A shopping centre with a second name, and a street that is spelled alike.</summary>
    public const string Dana = """
        [{"category":"landuse","name":"Pusat Dagangan Dana 1","namedetails":{"name:en":"Dana 1 Commercial Centre"},"boundingbox":["3.1095","3.1121","101.5820","101.5848"]},
         {"category":"highway","name":"Dana 1 Commercial Centre","boundingbox":["3.2","3.3","101.7","101.8"]},
         {"category":"building","name":"Dana 2 Commercial Centre","boundingbox":["3.2","3.3","101.7","101.8"]}]
        """;

    /// <summary>Null when it is down.</summary>
    public string? Answer { get; set; }

    /// <summary>For questions about a building, when they get another answer.</summary>
    public string? BuildingAnswer { get; set; }

    public List<string> Asked { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var question = Uri.UnescapeDataString(request.RequestUri!.AbsoluteUri);
        lock (Asked)
        {
            Asked.Add(question);
        }

        var answer = question.Contains("&q=", StringComparison.Ordinal) ? BuildingAnswer ?? Answer : Answer;
        return Task.FromResult(answer is null
            ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(answer, null, "application/json") });
    }
}
