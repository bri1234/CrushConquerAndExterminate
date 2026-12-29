/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotArgon.Managers.CampDefense;
using GameAi.AiBotArgon.Managers.Combat;
using GameAi.AiBotArgon.Managers.Opening;
using GameAi.AiBotArgon.Managers.Strategy;
using GameAi.BuildingPlacement.Common;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Entity;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.SpriteFiles;
using Xunit;
using static GameAi.AiBotArgon.Tests.ArgonTestMatch;

namespace GameAi.AiBotArgon.Tests;

/// <summary>Verifies the manager order and the camp site selected before the first decision.</summary>
public sealed class ArgonPreparationTests
{
    private static readonly CampBuildingSet Camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);

    /// <summary>Strategy runs first during decisions, and camp defense precedes general combat.</summary>
    [Fact]
    public void StrategyRunsFirstAndCampDefensePrecedesCombat()
    {
        var player = new ArgonPlayerAi(new AiPlayerSetup(1, GameSpriteFaction.Remnants, MultiplayerAiSkill.Normal,
            new StartPosition(), 1), ArgonConfiguration.Parse(null));

        Assert.IsType<StrategyManager>(player.Commander.Managers[0]);
        Assert.IsType<OpeningManager>(player.Commander.Managers[1]);
        Assert.IsType<CampDefenseManager>(player.Commander.Managers[^2]);
        Assert.IsType<CombatManager>(player.Commander.Managers[^1]);
    }

    /// <summary>The commander keeps the configuration of its slot and the start position of every participant.</summary>
    [Fact]
    public void CommanderKeepsConfigurationAndStartPositions()
    {
        GameCommander commander = Player(Create(configurationId: "aggressive")).Commander;

        Assert.Equal(ArgonConfiguration.Parse("aggressive"), commander.Configuration);
        Assert.Equal(ArgonPlayerId, commander.PlayerId);
        Assert.Equal([ArgonPlayerId, ArgonPlayerId + 1], commander.StartPositions.Keys.Order());
        Assert.Equal(20 * MapTile.WidthInPixels, commander.StartPositions[ArgonPlayerId].PosX);
        Assert.Equal(100 * MapTile.WidthInPixels, commander.StartPositions[ArgonPlayerId + 1].PosX);
    }

    /// <summary>Creating the match chooses a site and rates every oil source without failures.</summary>
    [Fact]
    public void PreparationChoosesSite()
    {
        HeadlessMatch match = Create();

        Assert.Empty(match.CreateResult().AiFailures);
        Assert.NotNull(Opening(match).Site);
        Assert.Equal(OilSourceCount, Opening(match).OilSafety.Count);
    }

    /// <summary>Assigns the starting infantry of every faction without claiming deployment vehicles.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants, 6)]
    [InlineData(GameSpriteFaction.Ashborn, 7)]
    [InlineData(GameSpriteFaction.Mechanoids, 8)]
    public void StartingCombatUnitsBelongToCampDefense(GameSpriteFaction faction, int infantryDefinitionId)
    {
        HeadlessMatch match = Create(argonFaction: faction);
        CampDefenseManager defense = Player(match).Commander.Managers.OfType<CampDefenseManager>().Single();
        Guid[] infantryIds = match.State.Map.Entities.OfType<MobileEntity>()
            .Where(unit => unit.OwnerId == ArgonPlayerId && unit.DefinitionId == infantryDefinitionId)
            .Select(unit => unit.Id)
            .ToArray();

        Assert.Equal(2, infantryIds.Length);
        Assert.Equal(infantryIds.Order(), defense.AssignedUnitIds.Order());
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>The same start always yields the same site.</summary>
    [Fact]
    public void SameStartYieldsTheSameSite()
    {
        HeadlessMatch first = Create();
        HeadlessMatch second = Create();

        Assert.Equal(Opening(first).Site!.HeadquartersAnchor, Opening(second).Site!.HeadquartersAnchor);
    }

    /// <summary>A standing headquarters is used as the camp site in a resumed match.</summary>
    [Fact]
    public void StandingCampIsTakenAsItIs()
    {
        HeadlessMatch match = Create(HeadlessStartingForce.DeployedBase);
        Building headquarters = Assert.Single(match.State.Map.Entities.OfType<Building>(), building =>
            building.OwnerId == ArgonPlayerId && building.DefinitionId == Camp.HeadquartersDefinitionId);

        Assert.Empty(match.CreateResult().AiFailures);
        Assert.Equal(AiGeometry.GetTile(headquarters.Position), Opening(match).Site!.HeadquartersAnchor);
    }

    /// <summary>Without a headquarters, deployed or mobile, no camp site is chosen.</summary>
    [Fact]
    public void WithoutHeadquartersNoSiteIsChosen()
    {
        HeadlessMatch match = Create(HeadlessStartingForce.UnitsWithoutProducers);
        CampDefenseManager defense = Player(match).Commander.Managers.OfType<CampDefenseManager>().Single();

        Assert.Empty(match.CreateResult().AiFailures);
        Assert.Null(Opening(match).Site);
        Assert.Empty(Opening(match).OilSafety);
        Assert.Equal(2, defense.AssignedUnitIds.Count);
    }

    /// <summary>An invalid configuration stops the match from being created.</summary>
    [Fact]
    public void InvalidConfigurationPreventsMatchCreation()
    {
        Assert.ThrowsAny<ArgumentException>(() => Create(configurationId: "unknown"));
    }
}
