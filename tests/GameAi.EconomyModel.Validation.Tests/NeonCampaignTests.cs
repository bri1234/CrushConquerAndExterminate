using GameAi.AiBotNeon.Models;
using GameAi.EconomyModel.TrainingApp.Learning;
using Xunit;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Protects independent game scoring and immutability during multi-network search.</summary>
public sealed class NeonCampaignTests
{
    /// <summary>Unfinished games use only a bounded training tiebreaker. Terminal outcomes take precedence.</summary>
    [Fact]
    public void TerminalResultsDominateMaterial()
    {
        var row = new CampaignStudy.Result(0, false, "test", null, 18000, 100000, 1, 50, 0, 0, 0, 0, [], 0);
        Assert.InRange(row.Fitness, .5, .9);
        Assert.Equal(0, (row with { Outcome = 0 }).Fitness);
        var behind = row with { OwnHealth = 1, EnemyHealth = 100000, OwnBuildings = 0, EnemyBuildings = 50 };
        Assert.InRange(behind.Fitness, .1, .5);
        Assert.Equal(1, (behind with { Outcome = 1 }).Fitness);
        Assert.Equal(1, row.Fitness + behind.Fitness, 8);
    }

    /// <summary>The control preserves all parent parameters while the proposed variants leave other policies alone.</summary>
    [Fact]
    public void CampaignPreservesUnmodifiedWeights()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var parent = NeonModelBundle.LoadEmbedded();
            var combat = parent.CombatModel!.CopyWeights();
            var composition = parent.CompositionModel!.CopyWeights();
            var control = CampaignStudy.Build(Path.Combine(root.FullName, "control"), parent, new(0, 0, 0, 0, 0));
            Assert.Equal(combat, control.CombatModel!.CopyWeights());
            Assert.Equal(composition, control.CompositionModel!.CopyWeights());
            var alternate = CampaignStudy.Build(Path.Combine(root.FullName, "alternate"), parent, new(12, 16, 16, 0, 0));
            var motorized = CampaignStudy.Build(Path.Combine(root.FullName, "mobile"), parent, new(0, 0, 0, 0, 0, 28));
            Assert.True(motorized.CompositionModel!.Motorized);
            Assert.False(control.CompositionModel!.Motorized);
            Assert.False(alternate.CompositionModel!.Motorized);
            Assert.Equal(parent.CombatModel.HiddenUnits + 4, alternate.CombatModel!.HiddenUnits);
            Assert.Equal(parent.CompositionModel.HiddenUnits + 3, alternate.CompositionModel!.HiddenUnits);
            Assert.Equal(parent.ExplorationModel!.CopyWeights(), alternate.ExplorationModel!.CopyWeights());
            Assert.Equal(combat, parent.CombatModel.CopyWeights());
            Assert.Equal(composition, parent.CompositionModel.CopyWeights());
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Recipes must verify both the frozen parent and the reconstructed weights.</summary>
    [Fact]
    public void RecipeChecksBothIdentities()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            string file = Path.Combine(root.FullName, "recipe.json");
            var recipe = new CampaignRecipe(NeonModelBundle.LoadEmbedded().Id,
                new(23, 8, 0, 0, 0), new(0, 0, 0, 0, 0, 28), "wrong");
            ExperienceStore.Save(file, recipe);
            string output = Path.Combine(root.FullName, "wrong");
            Assert.Throws<InvalidDataException>(() =>
                CampaignRecipe.Run(["neon-campaign-export", "--recipe", file, "--output", output], default));
            string other = Path.Combine(root.FullName, "other.json");
            ExperienceStore.Save(other, recipe with { Reference = "wrong" });
            Assert.Throws<InvalidDataException>(() =>
                CampaignRecipe.Run(["neon-campaign-export", "--recipe", other, "--output", output], default));
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Training does not consume any selection, ordinary field or qualification game.</summary>
    [Fact]
    public void TrainingUsesSeparateGames()
    {
        var games = CampaignStudy.Schedule();
        Assert.Equal(9, games.DistinctBy(c => (c.Own, c.Opponent)).Count());
        Assert.All(games, c => Assert.False(c.Micro));
        var other = FieldStudy.Schedule().Concat(NeonLeague.Schedule("fixed")).Concat(NeonLeague.Schedule("final"));
        Assert.Empty(games.Select(c => c.Seed).Intersect(other.Select(c => c.Seed)));
    }
}
