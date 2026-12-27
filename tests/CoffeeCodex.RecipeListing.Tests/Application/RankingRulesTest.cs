using CoffeeCodex.Application.Cups;
using CoffeeCodex.Domain.Cups;

namespace CoffeeCodex.RecipeListing.Tests.Application;

public sealed class RankingRulesTest
{
    [Fact]
    public void Place_InAnEmptyBand_NeedsNoComparison() =>
        Assert.Equal(new PlacingStep(0, null, 0), RankingRules.Place([], []));

    [Fact]
    public void Place_UpToSevenCups_FindsEveryPositionInThreeQuestions()
    {
        for (var count = 1; count <= 7; count++)
        {
            for (var wanted = 0; wanted <= count; wanted++)
            {
                var (step, asked) = Play(Ids(count), index => index < wanted ? ComparisonResult.Worse : ComparisonResult.Better);
                Assert.Equal(wanted, step.Position);
                Assert.InRange(asked, 1, 3);
            }
        }
    }

    [Fact]
    public void Place_InALongList_StopsAfterThreeQuestions()
    {
        var (step, asked) = Play(Ids(100), _ => ComparisonResult.Better);

        Assert.Equal((3, 6), (asked, step.Position));
    }

    [Fact]
    public void Place_TooCloseToCall_GoesDirectlyAboveTheOtherCup()
    {
        var (step, asked) = Play(Ids(5), _ => ComparisonResult.Tie);

        Assert.Equal((1, 2), (asked, step.Position));
    }

    [Fact]
    public void Place_AnswersThatNoLongerFit_AreAskedAgain()
    {
        var band = Ids(3);

        var step = RankingRules.Place(band, [new(band[1], ComparisonResult.Worse), new(Guid.NewGuid(), ComparisonResult.Better)]);

        Assert.Equal(new PlacingStep(null, band[2], 1), step);
    }

    [Theory]
    [InlineData(Reaction.Loved, 0, 1, 8.4)]
    [InlineData(Reaction.Fine, 0, 1, 5.0)]
    [InlineData(Reaction.NotForMe, 0, 1, 1.7)]
    [InlineData(Reaction.Loved, 0, 3, 9.5)]
    [InlineData(Reaction.Loved, 2, 3, 7.3)]
    public void Score_SpreadsCupsEvenlyInTheirBand(Reaction reaction, int position, int count, double expected) =>
        Assert.Equal((decimal)expected, RankingRules.Score(reaction, position, count));

    [Fact]
    public void ScoreAll_RanksLovedAboveFineAboveNotForMe()
    {
        CheckIn[] cups = [Cup(Reaction.NotForMe), Cup(Reaction.Loved), Cup(Reaction.Fine), Cup(Reaction.Loved)];

        RankingRules.ScoreAll(cups);

        Assert.Equal([4, 1, 3, 2], cups.Select(cup => cup.PersonalRank!.Value));
        Assert.True(cups[1].PersonalScore > cups[3].PersonalScore && cups[3].PersonalScore > cups[2].PersonalScore);
    }

    private static CheckIn Cup(Reaction reaction) => new() { Reaction = reaction };

    private static List<Guid> Ids(int count) => Enumerable.Range(0, count).Select(_ => Guid.NewGuid()).ToList();

    private static (PlacingStep Step, int Asked) Play(List<Guid> band, Func<int, ComparisonResult> answer)
    {
        var answers = new List<ComparisonAnswer>();
        while (true)
        {
            var step = RankingRules.Place(band, answers);
            if (step.CompareWith is not { } other)
            {
                return (step, answers.Count);
            }

            answers.Add(new ComparisonAnswer(other, answer(band.IndexOf(other))));
        }
    }
}
