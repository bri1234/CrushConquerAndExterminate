using GameAi.BuildOrder;
using GameAi.EconomyModel.Game;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Checks the baseline against actual faction catalogs without coupling it to game assemblies.</summary>
public sealed class ReferenceEconomyPolicyTests
{
    /// <summary>Every faction builds oil income and fulfills infantry demand using the shared training interface.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void BuildsAnEconomyForEveryFaction(GameSpriteFaction faction)
    {
        var definitions = GameEconomyDefinitions.Capture(faction);
        int unit = definitions.Roles[BuildOrderRoles.InfantryType1];
        var scenario = new EconomyScenario
        {
            MaximumTicks = 48000,
            Buildings = [new(definitions.Roles[BuildOrderRoles.Headquarters])],
        };
        var environment = new EconomyTrainingEnvironment(definitions);
        var policy = new ReferenceEconomyPolicy();
        var step = environment.Reset(scenario, new([new EconomyUnitGoal(Guid.NewGuid(), unit, 60)]), new(200, [1]));
        while (!step.IsTruncated)
        {
            var decision = policy.Decide(step.Context);
            step.Context.ValidateDecision(decision);
            step = environment.Step(decision);
            Assert.All(step.Context.Feedback, feedback => Assert.True(feedback.Status == EconomyActionStatus.Accepted, feedback.Reason));
        }

        Assert.Equal(1, step.Fulfillment);
        Assert.Equal(60, step.Result!.Units[unit].Available);
        Assert.True(step.Result.TankerIncome > 0);
        Assert.True(step.Result.Resources >= 200);
        Assert.Single(step.Result.Commands, command => command.Action.Kind == EconomyActionKind.Deploy);
        Assert.Equal(2, step.Result.Units[definitions.Roles[BuildOrderRoles.Tanker]].Available);
    }
}
