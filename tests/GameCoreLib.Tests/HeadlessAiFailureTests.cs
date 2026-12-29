/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Ai;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Verifies the read-only computer-player failure data exposed by headless results.</summary>
public sealed class HeadlessAiFailureTests
{
    private const string FactoryId = "headless-failure-test";
    private const string PreparationFactoryId = "headless-preparation-failure-test";

    /// <summary>Verifies that repeated failures and disabled slots survive result creation.</summary>
    [Fact]
    public void ResultReportsFailuresAndDisabledPlayerIds()
    {
        if (!PlayerAiCatalog.TryGet(FactoryId, out _))
        {
            PlayerAiCatalog.Register(new ThrowingPlayerAiFactory(FactoryId, failsPreparation: false));
        }

        HeadlessMatch match = HeadlessMatch.Create(new HeadlessMatchSetup(
            CreateLevel(),
            [
                new HeadlessPlayerSetup(
                    1,
                    GameSpriteFaction.Remnants,
                    teamId: 1,
                    aiSelection: new PlayerAiSelection(FactoryId)),
                new HeadlessPlayerSetup(2, GameSpriteFaction.Ashborn, teamId: 2),
            ]));
        HeadlessMatchResult beforeFailures = match.CreateResult();

        for (int tick = 0; tick < AiDirector.MaximumConsecutiveFailures + 2; tick++)
        {
            match.AdvanceTick();
        }

        HeadlessMatchResult result = match.CreateResult();

        Assert.Empty(beforeFailures.AiFailures);
        Assert.Empty(beforeFailures.DisabledPlayerIds);
        Assert.Equal(AiDirector.MaximumConsecutiveFailures, result.AiFailures.Count);
        HeadlessAiFailure last = result.AiFailures[^1];
        Assert.Equal(1, last.PlayerId);
        Assert.Equal(typeof(InvalidOperationException).FullName, last.ExceptionType);
        Assert.Equal("Expected headless test failure.", last.Message);
        Assert.Equal(AiDirector.MaximumConsecutiveFailures, last.ConsecutiveFailureCount);
        Assert.True(last.IsDisabled);
        Assert.Equal([1], result.DisabledPlayerIds);
    }

    /// <summary>Verifies that creating a match prepares its computer players before the first tick.</summary>
    [Fact]
    public void CreatingTheMatchPreparesComputerPlayers()
    {
        if (!PlayerAiCatalog.TryGet(PreparationFactoryId, out _))
        {
            PlayerAiCatalog.Register(new ThrowingPlayerAiFactory(PreparationFactoryId, failsPreparation: true));
        }

        HeadlessMatch match = HeadlessMatch.Create(new HeadlessMatchSetup(
            CreateLevel(),
            [
                new HeadlessPlayerSetup(
                    1,
                    GameSpriteFaction.Remnants,
                    teamId: 1,
                    aiSelection: new PlayerAiSelection(PreparationFactoryId)),
                new HeadlessPlayerSetup(2, GameSpriteFaction.Ashborn, teamId: 2),
            ]));

        HeadlessAiFailure failure = Assert.Single(match.CreateResult().AiFailures);
        Assert.Equal(1, failure.PlayerId);
        Assert.Equal(0, failure.Tick);
        Assert.Equal("Expected headless preparation failure.", failure.Message);
    }

    /// <summary>Creates a plain level with all supported start positions.</summary>
    /// <returns>The reusable level template.</returns>
    private static GameLevel CreateLevel()
    {
        var level = new GameLevel(new GameMap(100, 100));
        for (int index = 0; index < GameRules.MaximumPlayerCount; index++)
        {
            level.AddStartPosition(new StartPosition
            {
                PosX = 320 + index % 4 * 640,
                PosY = 320 + index / 4 * 1280,
            });
        }

        return level;
    }

    /// <summary>Creates a deterministic player which fails every decision, and optionally its preparation.</summary>
    /// <param name="id">The factory identifier.</param>
    /// <param name="failsPreparation">Whether the created players also fail their preparation.</param>
    private sealed class ThrowingPlayerAiFactory(string id, bool failsPreparation) : IPlayerAiFactory
    {
        /// <inheritdoc/>
        public string Id => id;

        /// <inheritdoc/>
        public string DisplayName => "Headless failure test";

        /// <inheritdoc/>
        public IPlayerAi Create(AiPlayerSetup setup, string? configurationId) =>
            new ThrowingPlayerAi(setup.PlayerId, failsPreparation);
    }

    /// <summary>Fails every scheduled decision to exercise the director isolation boundary.</summary>
    private sealed class ThrowingPlayerAi : IPlayerAi
    {
        /// <inheritdoc/>
        public int PlayerId
        {
            get;
        }

        /// <inheritdoc/>
        public AiSkillProfile Profile { get; } = new(MultiplayerAiSkill.Normal, 1, 8);

        /// <summary>Gets whether the preparation fails as well.</summary>
        private bool FailsPreparation
        {
            get;
        }

        /// <summary>Creates a failing player for the requested slot.</summary>
        /// <param name="playerId">The slot controlled by this test player.</param>
        /// <param name="failsPreparation">Whether the preparation fails as well.</param>
        public ThrowingPlayerAi(int playerId, bool failsPreparation)
        {
            PlayerId = playerId;
            FailsPreparation = failsPreparation;
        }

        /// <inheritdoc/>
        public void Prepare(AiWorldView world)
        {
            if (FailsPreparation)
            {
                throw new InvalidOperationException("Expected headless preparation failure.");
            }
        }

        /// <inheritdoc/>
        public void Think(AiWorldView world, AiCommandIssuer commands) =>
            throw new InvalidOperationException("Expected headless test failure.");
    }
}
