/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotArgon;
using GameApp.Application;
using GameApp.GameScreen;
using GameApp.Simulation;
using GameCoreLib.Multiplayer;
using GameApp.Application.Screens;
using GameCoreLib.Entity;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameApp.Tests;

/// <summary>Verifies the deterministic participant setup of the simulated test arena.</summary>
public sealed class TestArenaScenarioTests
{
    /// <summary>Pacing changes leave the real bot's decisions and world state identical at the same tick.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(8)]
    [InlineData(16)]
    [InlineData(32)]
    public void BotArenaPacingIsDeterministic(int speed)
    {
        var reference = HeadlessMatch.Create(TestArenaScreen.CreateBotSetup(CreateLevel(2), "MLTI_05"));
        var paced = HeadlessMatch.Create(TestArenaScreen.CreateBotSetup(CreateLevel(2), "MLTI_05"));
        var clock = new SimulationClock(arena: true) { Speed = (SimulationSpeed)speed };
        for (int tick = 0; tick < 320; tick++)
        {
            reference.AdvanceTick();
        }

        for (int frame = 0; frame < 1000 && paced.CurrentTick < 320; frame++)
        {
            int ticks = clock.TakeTicks(TimeSpan.FromMilliseconds(50), 20);
            for (int tick = 0; tick < ticks; tick++)
            {
                paced.AdvanceTick();
            }
        }
        Assert.Equal(320, paced.CurrentTick);
        Assert.Equal(GameStateSnapshotCodec.Serialize(reference.State), GameStateSnapshotCodec.Serialize(paced.State));
        Assert.Empty(paced.CreateResult().AiFailures);
    }

    /// <summary>Creates one Argon player and one passive opponent at fixed starts.</summary>
    [Fact]
    public void BotScenarioUsesOneComputerPlayerAndOnePassiveParticipant()
    {
        GameLevel level = CreateLevel(startCount: 2);

        HeadlessMatchSetup setup = TestArenaScreen.CreateBotSetup(level, "MLTI_05");

        Assert.Equal("MLTI_05", setup.MapName);
        Assert.NotEqual(0, setup.RandomSeed);
        Assert.Equal(HeadlessStartingForce.Standard, setup.StartingForce);
        Assert.Equal(2, setup.Players.Count);
        Assert.Equal(ArgonPlayerAiFactory.FactoryId, setup.Players[0].AiSelection?.FactoryId);
        Assert.Null(setup.Players[1].AiSelection);
        Assert.Equal(0, setup.StartPositionIndices?[1]);
        Assert.Equal(1, setup.StartPositionIndices?[2]);
    }

    /// <summary>The chosen faction, skill, configuration, and seed reach the match setup.</summary>
    [Fact]
    public void BotScenarioUsesConfirmedSettings()
    {
        var options = new BotArenaOptions(GameSpriteFaction.Ashborn,
            GameCoreLib.Multiplayer.Lobby.MultiplayerAiSkill.High, "aggressive", 123456);

        HeadlessMatchSetup setup = TestArenaScreen.CreateBotSetup(CreateLevel(2), "MLTI_05", options);

        Assert.Equal(options.Faction, setup.Players[0].Faction);
        Assert.Equal(options.Skill, setup.Players[0].Skill);
        Assert.Equal(options.ConfigurationId, setup.Players[0].AiSelection?.ConfigurationId);
        Assert.Equal(options.RandomSeed, setup.RandomSeed);
        Assert.Null(setup.Players[1].AiSelection);
    }

    /// <summary>Keeps the map's own players, which map entities reference, and adds one player per faction.</summary>
    [Fact]
    public void PlacementDisplayLevelKeepsMapPlayersAndAddsFactionPlayers()
    {
        GameLevel template = CreateLevel(startCount: 2);
        template.AddPlayer(new GamePlayer(0, GameSpriteFaction.None, colorIndex: 0));

        GameLevel level = TestArenaScreen.CreatePlacementDisplayLevel(template);

        Assert.Same(template.Map, level.Map);
        Assert.Equal(template.StartPositions, level.StartPositions);
        Assert.Equal(
            new[]
            {
                GameSpriteFaction.None,
                GameSpriteFaction.Remnants,
                GameSpriteFaction.Ashborn,
                GameSpriteFaction.Mechanoids,
            },
            level.Players.Select(player => player.Faction));
        Assert.Equal(0, level.Players[0].Id);
        Assert.Equal(level.Players.Count, level.Players.Select(player => player.Id).Distinct().Count());
    }

    /// <summary>Keeps neutral entity owners while using match metadata for overlapping player identifiers.</summary>
    [Fact]
    public void BotDisplayLevelKeepsMapOwnersAndPrefersMatchPlayers()
    {
        GameLevel template = CreateLevel(startCount: 2);
        var neutralPlayer = new GamePlayer(0, GameSpriteFaction.None, colorIndex: 0);
        template.AddPlayer(neutralPlayer);
        template.AddPlayer(new GamePlayer(1, GameSpriteFaction.Ashborn, colorIndex: 5));
        template.Map.AddEntity(new TechBunker(FixedVector2.FromPixels(640, 640), ownerId: 0, spriteId: 252));
        var match = HeadlessMatch.Create(TestArenaScreen.CreateBotSetup(template, "MLTI_02"));

        GameLevel level = TestArenaScreen.CreateDisplayLevel(match.State, template);

        Assert.Same(match.State.Map, level.Map);
        Assert.Equal(template.StartPositions, level.StartPositions);
        Assert.Contains(level.Map.Entities, entity => entity is TechBunker && entity.OwnerId == 0);
        Assert.All(level.Map.Entities, entity =>
            Assert.Single(level.Players, player => player.Id == entity.OwnerId));
        Assert.Same(neutralPlayer, Assert.Single(level.Players, player => player.Id == 0));
        GamePlayer botPlayer = Assert.Single(level.Players, player => player.Id == 1);
        Assert.Equal(GameSpriteFaction.Remnants, botPlayer.Faction);
        Assert.Equal(0, botPlayer.ColorIndex);
        Assert.Equal(3, level.Players.Count);
    }

    /// <summary>Refuses a bot scenario on a map that cannot hold its passive participant.</summary>
    [Fact]
    public void BotScenarioRequiresTwoStartPositions()
    {
        GameLevel level = CreateLevel(startCount: 1);

        Assert.Throws<InvalidOperationException>(
            () => TestArenaScreen.CreateBotSetup(level, "MLTI_02"));
    }

    /// <summary>Creates a small level with the requested number of starts.</summary>
    /// <param name="startCount">The number of start positions to add.</param>
    /// <returns>The prepared level.</returns>
    private static GameLevel CreateLevel(int startCount)
    {
        var level = new GameLevel(new GameMap(32, 32));
        for (int index = 0; index < startCount; index++)
        {
            level.AddStartPosition(new StartPosition
            {
                PosX = (index + 4) * MapTile.WidthInPixels,
                PosY = (index + 4) * MapTile.HeightInPixels,
            });
        }

        return level;
    }
}
