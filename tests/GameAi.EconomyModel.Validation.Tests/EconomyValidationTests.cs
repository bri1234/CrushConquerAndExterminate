using GameAi.EconomyModel.Game;
using Xunit;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Checks the public scripted-validation API independently of any application host.</summary>
public sealed class EconomyValidationTests
{
    /// <summary>Runs a scripted production command through both the model and the game.</summary>
    [Fact]
    public void ValidatesScriptedScenario()
    {
        var scenario = new EconomyScenario { MaximumTicks = 600 };
        var result = EconomyValidation.Validate(GameEconomyDefinitions.Capture(), scenario, [new(0, new(EconomyActionKind.Produce, 75, 1))]);
        Assert.True(result.Replay.Matches);
        Assert.Single(result.Model.Commands);
        Assert.Contains(result.Model.Completions, completion => completion.ProductId == 75);
    }

    /// <summary>An empty script validates a run without commands until the scenario's time limit.</summary>
    [Fact]
    public void ValidatesEmptyScript()
    {
        var result = EconomyValidation.Validate(GameEconomyDefinitions.Capture(), new EconomyScenario { MaximumTicks = 10 }, []);
        Assert.True(result.Replay.Matches);
        Assert.Empty(result.Model.Commands);
        Assert.Equal(10, result.Model.FinalTick);
    }

    /// <summary>Programmatic callers can cancel before any simulation work starts.</summary>
    [Fact]
    public void ObservesCancellation() => Assert.Throws<OperationCanceledException>(() =>
        EconomyValidation.Validate(GameEconomyDefinitions.Capture(), new(), [], new CancellationToken(true)));
}
