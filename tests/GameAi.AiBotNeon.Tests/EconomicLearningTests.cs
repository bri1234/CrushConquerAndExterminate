using GameAi.AiBotNeon.Managers.Economy;
using GameAi.BuildOrder;
using GameAi.EconomyModel;
using GameAi.EconomyModel.Game;
using Xunit;

namespace GameAi.AiBotNeon.Tests;

/// <summary>Checks conservative credit assignment for completed, isolated tanker investments.</summary>
public sealed class EconomicLearningTests
{
    private static readonly EconomyDefinitions Definitions = GameEconomyDefinitions.Capture();
    private static int Tanker => Definitions.Roles[BuildOrderRoles.Tanker];

    /// <summary>Requested production earns nothing until completion and a full income observation window.</summary>
    [Fact]
    public void CompletedInvestmentLearnsAndContinuesAfterSave()
    {
        var learning = new EconomicLearning();
        var before = Context(0, 2, 5);
        var intent = new EconomyActionIntent(Guid.NewGuid(), new(EconomyActionKind.Produce, Tanker));
        learning.Track(before, intent);
        learning.Observe(Context(100, 2, 10));
        Assert.Equal(0, learning.Experience.Outcomes);
        learning.Observe(Context(200, 3, 10));
        var restored = new EconomicLearning();
        restored.RestoreState(learning.SaveState());
        var after = Context(200 + 30 * Definitions.TicksPerSecond, 3, 10);
        learning.Observe(after);
        restored.Observe(after);
        Assert.Equal(1, learning.Experience.Outcomes);
        Assert.True(learning.Correction(before, new(intent.Action)) > 0);
        Assert.Equal(learning.SaveState().GetRawText(), restored.SaveState().GetRawText());
        learning.Observe(after);
        Assert.Equal(1, learning.Experience.Outcomes);
    }

    /// <summary>Concurrent investment, source depletion and a lost completed tanker cancel attribution.</summary>
    [Theory]
    [InlineData("parallel")]
    [InlineData("depleted")]
    [InlineData("lost")]
    public void AmbiguousInvestmentIsDiscarded(string change)
    {
        var learning = new EconomicLearning();
        var intent = new EconomyActionIntent(Guid.NewGuid(), new(EconomyActionKind.Produce, Tanker));
        learning.Track(Context(0, 2, 5), intent);
        learning.Observe(Context(100, 3, 10));
        if (change == "parallel") learning.Track(Context(101, 3, 10), intent with { Id = Guid.NewGuid() });
        else learning.Observe(Context(101, change == "lost" ? 2 : 3, 10, depleted: change == "depleted"));
        learning.Observe(Context(1000, 3, 20));
        Assert.Equal(0, learning.Experience.Outcomes);
        Assert.Equal(1, learning.CancelledTrials);
    }

    /// <summary>Constructs detached, valid economic observations without simulator-only future information.</summary>
    private static EconomyDecisionContext Context(int tick, int tankers, double income, bool depleted = false)
    {
        int station = Definitions.Roles[BuildOrderRoles.PowerStation];
        int extractor = Definitions.Roles[BuildOrderRoles.OilExtractor];
        var observation = new EconomyObservation(tick, 10000, [new(1, station, 0), new(2, extractor, 0, 1)],
            new Dictionary<int, EconomyUnitCount> { [Tanker] = new(tankers) }, [], [new(1, depleted ? 0 : 10000, 10, 2, false, 0)])
        { Metrics = new(IncomePerSecond: income) };
        return new(observation, Definitions, new(2, 10, 1), new([], new(DesiredIncomePerSecond: 20)), new(0, [1]));
    }
}
