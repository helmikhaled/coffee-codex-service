namespace CoffeeCodex.Infrastructure.Places;

/// <summary>
/// Finds near misses such as "seng haut" for "seng huat", by comparing groups of three letters.
/// Works like word_similarity in Postgres, which the limits were chosen with.
/// </summary>
internal sealed class WordSimilarity(string typed)
{
    private readonly HashSet<string> _typed = [.. Trigrams(typed)];

    /// <summary>From 0 to 1: how much the best matching stretch of the text is like what was typed.</summary>
    public double To(string text)
    {
        var trigrams = Trigrams(text).ToList();
        var best = 0.0;
        for (var start = 0; start < trigrams.Count; start++)
        {
            if (!_typed.Contains(trigrams[start]))
            {
                continue;
            }

            var stretch = new HashSet<string>();
            var shared = 0;
            for (var end = start; end < trigrams.Count; end++)
            {
                if (stretch.Add(trigrams[end]) && _typed.Contains(trigrams[end]))
                {
                    shared++;
                    best = Math.Max(best, (double)shared / (_typed.Count + stretch.Count - shared));
                }
            }
        }

        return best;
    }

    private static IEnumerable<string> Trigrams(string text)
    {
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var padded = $"  {word} ";
            for (var index = 0; index + 3 <= padded.Length; index++)
            {
                yield return padded.Substring(index, 3);
            }
        }
    }
}
