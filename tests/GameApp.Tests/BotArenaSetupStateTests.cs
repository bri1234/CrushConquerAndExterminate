using GameAi.AiBotNeon;
using GameAi.AiBotNeon.Managers.Opening;
using GameApp.Application;
using GameApp.Application.Screens;
using GameCoreLib.Ai;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameApp.Tests;

/// <summary>Checks the editable bot settings and their validated match snapshot.</summary>
public sealed class BotArenaSetupStateTests
{
    /// <summary>The initial selection reproduces the former arena setup.</summary>
    [Fact]
    public void DefaultsSelectBalancedRemnants()
    {
        var state = new BotArenaSetupState();
        state.SetAvailableMaps(["MLTI_01", "MLTI_02", "MLTI_05"]);

        Assert.True(state.TryCreateOptions(out BotArenaOptions? options, out _));
        Assert.Equal(BotArenaOptions.Default, options);
    }

    /// <summary>All three factions keep their names in both interface languages.</summary>
    [Fact]
    public void FactionNamesStayTheSameInEnglishAndGerman()
    {
        var state = new BotArenaSetupState();
        const int factionRow = 2;

        foreach (string name in new[] { "Remnants", "Ashborn", "Mechanoids" })
        {
            string label = state.GetSetting(factionRow).Value;
            Assert.Equal(name, GameText.Translate(label, GameLanguage.English));
            Assert.Equal(name, GameText.Translate(label, GameLanguage.German));

            state.Cycle(factionRow, 1);
        }
    }

    /// <summary>Custom priorities are encoded for Argon and invalid numbers prevent starting.</summary>
    [Fact]
    public void CustomPrioritiesAreValidatedBeforeStarting()
    {
        var state = new BotArenaSetupState();
        state.SetAvailableMaps(["MLTI_02"]);
        state.Cycle(4, -1);
        Assert.True(state.UsesCustomPriorities);
        state.Priorities[0].SetValue("0.5");
        state.Priorities[1].SetValue("0");
        state.Priorities[2].SetValue("1");

        Assert.True(state.TryCreateOptions(out BotArenaOptions? options, out _));
        Assert.Equal("priorities:0.5:0:1", options!.ConfigurationId);

        state.Priorities[0].SetValue("1.5");
        Assert.False(state.TryCreateOptions(out _, out string? error));
        Assert.Contains("0 to 1", error);
    }

    /// <summary>A configuration choice and signed integer seed survive the setup snapshot.</summary>
    [Fact]
    public void ConfigurationAndSeedArePassedThrough()
    {
        var state = new BotArenaSetupState();
        state.SetAvailableMaps(["MLTI_02", "MLTI_05"]);
        state.Cycle(0, 1);
        state.Cycle(2, 1);
        state.Cycle(3, 1);
        state.Cycle(4, 1);
        state.Seed.SetValue("-42");

        Assert.True(state.TryCreateOptions(out BotArenaOptions? options, out _));
        Assert.Equal("economy", options!.ConfigurationId);
        Assert.Equal(-42, options.RandomSeed);
        Assert.NotEqual(BotArenaOptions.Default.Faction, options.Faction);
        Assert.NotEqual(BotArenaOptions.Default.Skill, options.Skill);

        state.Seed.SetValue("2147483648");
        Assert.False(state.TryCreateOptions(out _, out string? error));
        Assert.Contains("32-bit", error);
    }

    /// <summary>The map choice wraps and is passed to the arena with the other settings.</summary>
    [Fact]
    public void SelectedMapIsIncludedInOptions()
    {
        var state = new BotArenaSetupState();
        state.SetAvailableMaps(["MLTI_01", "MLTI_02", "MLTI_05"]);

        state.Cycle(0, 1);

        Assert.True(state.TryCreateOptions(out BotArenaOptions? options, out _));
        Assert.Equal("MLTI_05", options!.MapName);

        state.Cycle(0, 1);
        Assert.Equal("MLTI_01", state.GetSetting(0).Value);
    }

    /// <summary>A refreshed asset set keeps a selected map when it is still available.</summary>
    [Fact]
    public void ReloadedMapsRetainValidSelection()
    {
        var state = new BotArenaSetupState();
        state.SetAvailableMaps(["MLTI_02", "MLTI_05"]);
        state.Cycle(0, 1);

        state.SetAvailableMaps(["MLTI_01", "MLTI_05"]);
        Assert.Equal("MLTI_05", state.GetSetting(0).Value);

        state.SetAvailableMaps(["MLTI_01"]);
        Assert.Equal("MLTI_01", state.GetSetting(0).Value);
    }

    /// <summary>Neon can be selected in the arena and start its opening for each faction.</summary>
    /// <param name="faction">The faction selected in the setup menu.</param>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void NeonSelectionCreatesAnArenaPlayer(GameSpriteFaction faction)
    {
        var state = new BotArenaSetupState();
        state.SetAvailableMaps(["MLTI_02"]);
        state.Cycle(4, -1);
        state.Priorities[0].SetValue("invalid");
        state.Focus(5);

        for (int step = 0; step < PlayerAiCatalog.All.Count &&
            state.SelectedFactory.Id != NeonPlayerAiFactory.FactoryId; step++)
        {
            state.Cycle(1, 1);
        }
        for (int step = 0; step < 3 && state.Faction != faction; step++)
        {
            state.Cycle(2, 1);
        }

        Assert.Equal("Neon (prototype)", state.GetSetting(1).Value);
        Assert.Null(state.FocusedRow);
        Assert.DoesNotContain(BotArenaSetting.Configuration, state.VisibleSettings);
        Assert.DoesNotContain(BotArenaSetting.Defense, state.VisibleSettings);
        Assert.True(state.TryCreateOptions(out BotArenaOptions? options, out string? error), error);
        Assert.Equal(NeonPlayerAiFactory.FactoryId, options!.BotId);
        Assert.Equal(faction, options.Faction);
        Assert.Null(options.ConfigurationId);

        var level = new GameLevel(new GameMap(100, 100));
        level.AddStartPosition(new StartPosition { PosX = 320, PosY = 320 });
        level.AddStartPosition(new StartPosition { PosX = 2400, PosY = 2400 });
        HeadlessMatchSetup setup = TestArenaScreen.CreateBotSetup(level, options.MapName, options);
        HeadlessMatch match = HeadlessMatch.Create(setup);
        NeonPlayerAi neon = Assert.IsType<NeonPlayerAi>(Assert.Single(match.ComputerPlayers));

        for (int tick = 0; tick < neon.Profile.ThinkIntervalTicks * 3; tick++)
        {
            match.AdvanceTick();
        }

        Assert.Empty(match.CreateResult().AiFailures);
        Assert.Empty(match.CreateResult().DisabledPlayerIds);
        Assert.False(neon.Commander.Managers.OfType<OpeningManager>().Single().IsCompleted);
        Assert.DoesNotContain(match.State.Production.Orders, order => order.PlayerId == neon.PlayerId);
        Assert.Equal(setup.Resources, match.State.Production.Players[neon.PlayerId].Resources);
    }
}
