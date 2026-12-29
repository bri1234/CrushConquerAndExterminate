/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.

This program is distributed in the hope that it will be useful,
but WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
GNU General Public License for more details.

You should have received a copy of the GNU General Public License
along with this program. If not, see <http://www.gnu.org/licenses/>.
*/

using GameCoreLib.Ai;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies registration and lookup of computer-player play styles.
/// </summary>
public sealed class PlayerAiCatalogTests
{
    /// <summary>Keeps normal production for humans and factories without explicit economy overrides.</summary>
    [Fact]
    public void DefaultFactoryAndHumanKeepNormalProduction()
    {
        var factory = new StubPlayerAiFactory("catalog-default-production", "Default production");
        PlayerAiCatalog.Register(factory);
        foreach (PlayerAiSelection? selection in new PlayerAiSelection?[] { null, new(factory.Id) })
        {
            PlayerProductionState player = PlayerAiCatalog.CreateProductionState(
                1, GameSpriteFaction.Remnants, 5000, 5, selection, MultiplayerAiSkill.Normal);
            Assert.Equal(100, player.ProductionCostPercent);
            Assert.Equal(100, player.ProductionTimePercent);
        }
    }

    /// <summary>
    /// Verifies that an unregistered style is reported instead of silently falling back.
    /// </summary>
    [Fact]
    public void UnknownStyleIsRejected()
    {
        Assert.False(PlayerAiCatalog.TryGet("no-such-style", out _));
        Assert.Throws<ArgumentException>(() =>
            PlayerAiCatalog.Create(
                new PlayerAiSelection("no-such-style"),
                AiTestScenario.CreateSetup()));
    }

    /// <summary>
    /// Verifies that adding a play style needs nothing but one registration call.
    /// </summary>
    [Fact]
    public void RegisteringAddsOneStyle()
    {
        var registered = new StubPlayerAiFactory("catalog-test-style", "Test");

        PlayerAiCatalog.Register(registered);

        Assert.True(PlayerAiCatalog.TryGet("CATALOG-TEST-STYLE", out IPlayerAiFactory? factory));
        Assert.Same(registered, factory);
        Assert.Equal(
            7,
            PlayerAiCatalog.Create(
                    new PlayerAiSelection("catalog-test-style"),
                    AiTestScenario.CreateSetup(playerId: 7))
                .PlayerId);
    }

    /// <summary>
    /// Verifies that two implementations can create independently configured player slots.
    /// </summary>
    [Fact]
    public void DifferentSelectionsUseTheirOwnFactoriesAndConfigurations()
    {
        var firstFactory = new StubPlayerAiFactory("catalog-first-style", "First");
        var secondFactory = new StubPlayerAiFactory("catalog-second-style", "Second");
        PlayerAiCatalog.Register(firstFactory);
        PlayerAiCatalog.Register(secondFactory);

        IPlayerAi first = PlayerAiCatalog.Create(
            new PlayerAiSelection(firstFactory.Id, "aggressive"),
            AiTestScenario.CreateSetup(playerId: 3));
        IPlayerAi second = PlayerAiCatalog.Create(
            new PlayerAiSelection(secondFactory.Id, "defensive"),
            AiTestScenario.CreateSetup(playerId: 5));
        var director = new AiDirector([second, first]);

        Assert.Equal([3, 5], director.Players.Select(player => player.PlayerId));
        Assert.Equal([(3, "aggressive")], firstFactory.CreatedPlayers);
        Assert.Equal([(5, "defensive")], secondFactory.CreatedPlayers);
    }

    /// <summary>
    /// Verifies that a second implementation cannot silently take over another factory's ID.
    /// </summary>
    [Fact]
    public void DuplicateFactoryIdentifierIsRejected()
    {
        PlayerAiCatalog.Register(new StubPlayerAiFactory("catalog-duplicate-style", "First"));

        ArgumentException exception = Assert.Throws<ArgumentException>(() =>
            PlayerAiCatalog.Register(
                new StubPlayerAiFactory("CATALOG-DUPLICATE-STYLE", "Second")));

        Assert.Equal("factory", exception.ParamName);
    }

    /// <summary>
    /// A play style that exists only to be registered.
    /// </summary>
    /// <param name="id">The style identifier.</param>
    /// <param name="displayName">The style name.</param>
    private sealed class StubPlayerAiFactory(string id, string displayName) : IPlayerAiFactory
    {
        /// <summary>Gets the slots and configurations passed to this factory.</summary>
        internal List<(int PlayerId, string? ConfigurationId)> CreatedPlayers { get; } = [];

        /// <inheritdoc/>
        public string Id { get; } = id;

        /// <inheritdoc/>
        public string DisplayName { get; } = displayName;

        /// <inheritdoc/>
        public IPlayerAi Create(AiPlayerSetup setup, string? configurationId)
        {
            CreatedPlayers.Add((setup.PlayerId, configurationId));
            return new RecordingPlayerAi(setup.PlayerId, AiSkillProfile.FromSkill(setup.Skill));
        }
    }
}
