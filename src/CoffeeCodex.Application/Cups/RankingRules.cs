using CoffeeCodex.Domain.Cups;

namespace CoffeeCodex.Application.Cups;

public sealed record ComparisonAnswer(Guid OtherId, ComparisonResult Result);

/// <param name="Position">Where the cup goes in its band, as far as the answers tell.</param>
/// <param name="CompareWith">The cup to ask about next, which makes the position more exact. Null once it is known.</param>
/// <param name="Accepted">How many of the answers still fit the list.</param>
public sealed record PlacingStep(int Position, Guid? CompareWith, int Accepted);

/// <summary>How a cup gets its place on someone's list, and its score.</summary>
public static class RankingRules
{
    public const int MaxComparisons = 3;

    /// <summary>
    /// Narrows down where a new cup belongs in its band by asking about the middle cup each time.
    /// Answers that no longer match the list, for example after a change on another device, are dropped.
    /// </summary>
    /// <param name="band">The person's other cups with the same reaction, best first.</param>
    public static PlacingStep Place(IReadOnlyList<Guid> band, IReadOnlyList<ComparisonAnswer> answers)
    {
        var (low, high, accepted) = (0, band.Count, 0);
        while (low < high && accepted < MaxComparisons)
        {
            var middle = (low + high) / 2;
            if (accepted >= answers.Count || answers[accepted].OtherId != band[middle])
            {
                return new PlacingStep(middle, band[middle], accepted);
            }

            switch (answers[accepted++].Result)
            {
                case ComparisonResult.Better:
                    high = middle;
                    break;
                case ComparisonResult.Worse:
                    low = middle + 1;
                    break;
                default:
                    return new PlacingStep(middle, null, accepted);
            }
        }

        return new PlacingStep((low + high) / 2, null, accepted);
    }

    /// <summary>Spreads the cups of one band evenly over its scores.</summary>
    public static decimal Score(Reaction reaction, int position, int bandCount)
    {
        var (bottom, top) = reaction switch
        {
            Reaction.Loved => (6.7m, 10.0m),
            Reaction.Fine => (3.4m, 6.6m),
            _ => (0.0m, 3.3m),
        };

        return Math.Round(top - ((position + 0.5m) * (top - bottom) / bandCount), 1, MidpointRounding.AwayFromZero);
    }

    /// <summary>Gives every cup its score and rank. The cups of each band must already be best first.</summary>
    public static void ScoreAll(IEnumerable<CheckIn> cups)
    {
        var rank = 1;
        foreach (var band in cups.GroupBy(cup => cup.Reaction).OrderByDescending(band => band.Key))
        {
            var count = band.Count();
            var position = 0;
            foreach (var cup in band)
            {
                cup.PersonalScore = Score(band.Key, position++, count);
                cup.PersonalRank = rank++;
            }
        }
    }
}
