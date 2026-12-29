/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotNeon.Managers.Opening;
using GameAi.AiBotNeon.Managers.Demand;
using GameAi.EconomyModel;
using GameAi.BuildingPlacement.Common;
using GameCoreLib.Ai;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.SpriteFiles;

namespace GameAi.AiBotNeon.Tests;

/// <summary>Retains the explicit reference-policy fixture for pre-NN2 opening, economy and teacher regressions.</summary>
internal static class NeonTestMatch
{
    /// <summary>Registers the explicit reference once before any fixture is created.</summary>
    static NeonTestMatch() => PlayerAiCatalog.Register(new ReferenceFactory());

    /// <summary>The slot controlled by Neon.</summary>
    internal const int PlayerId = 1;

    /// <summary>Creates the same open terrain and near-source arrangement used by Argon's opening tests.</summary>
    /// <param name="faction">The faction controlled by Neon.</param>
    /// <param name="startingForce">The initial force of both participants.</param>
    /// <param name="observer">An optional command and diagnostics collector.</param>
    /// <param name="farOil">Whether Neon's only source is too distant for a camp-site selection.</param>
    /// <param name="standingCamp">Whether both opening buildings already stand before AI preparation.</param>
    /// <param name="economy">Whether to retain Neon's default demand instead of isolating the opening.</param>
    /// <param name="fogOfWar">The visibility rule used to exercise permitted strategy observations.</param>
    /// <param name="resources">Initial resources available to each participant.</param>
    /// <returns>The match with Neon already prepared.</returns>
    internal static HeadlessMatch Create(GameSpriteFaction faction = GameSpriteFaction.Remnants,
        HeadlessStartingForce startingForce = HeadlessStartingForce.Standard,
        IMatchObserver? observer = null, bool farOil = false, bool standingCamp = false, bool economy = false,
        MultiplayerFogOfWarMode fogOfWar = MultiplayerFogOfWarMode.Off, int resources = HeadlessMatchSetup.DefaultResources)
    {
        var level = new GameLevel(new GameMap(128, 128));
        foreach ((int x, int y) in new[] { (20, 20), (100, 100) })
        {
            level.AddStartPosition(new StartPosition
            {
                PosX = x * MapTile.WidthInPixels,
                PosY = y * MapTile.HeightInPixels,
            });
            if (farOil && x < 64)
            {
                AddOil(level, x + 75, y);
                continue;
            }

            AddOil(level, x + 12, y + 6);
            AddOil(level, x - 4, y + 18);
            AddOil(level, x < 64 ? x + 32 : x - 32, y);
        }

        if (standingCamp)
        {
            CampBuildingSet camp = CampBuildingSet.Resolve(faction);
            level.Map.AddEntity(CreateBuilding(camp.HeadquartersDefinitionId, 20, 20));
            Building extractor = CreateBuilding(camp.OilExtractorDefinitionId, 32, 26);
            level.Map.AddEntity(extractor);
        }

        HeadlessMatch match = HeadlessMatch.Create(new HeadlessMatchSetup(level,
        [
            new HeadlessPlayerSetup(PlayerId, faction, teamId: 1,
                aiSelection: new PlayerAiSelection("neon-reference-regression")),
            new HeadlessPlayerSetup(2, GameSpriteFaction.Mechanoids, teamId: 2),
        ])
        {
            StartingForce = startingForce,
            FogOfWarMode = fogOfWar,
            Resources = resources,
            RandomSeed = 4711,
            StartPositionIndices = new Dictionary<int, int> { [PlayerId] = 0, [2] = 1 },
        }, observer);

        if (!economy && match.ComputerPlayers.OfType<NeonPlayerAi>().SingleOrDefault() is { } neon)
        {
            neon.Commander.Managers.OfType<DemandManager>().Single().Publish(EconomyDemand.Empty);
        }

        return match;
    }

    /// <summary>Exercises historical reference decisions explicitly after the lobby default becomes neural.</summary>
    private sealed class ReferenceFactory : IPlayerAiFactory
    {
        /// <inheritdoc/>
        public string Id => "neon-reference-regression";
        /// <inheritdoc/>
        public string DisplayName => "Neon reference regression";
        /// <inheritdoc/>
        public IPlayerAi Create(AiPlayerSetup setup, string? configurationId) => new NeonPlayerAi(setup);
    }

    /// <summary>Gets the retained opening manager of the match.</summary>
    /// <param name="match">The prepared match.</param>
    internal static OpeningManager Opening(HeadlessMatch match) =>
        match.ComputerPlayers.OfType<NeonPlayerAi>().Single().Commander.Managers.OfType<OpeningManager>().Single();

    /// <summary>Advances real simulation ticks until a condition holds or a deadline is reached.</summary>
    /// <param name="match">The running match.</param>
    /// <param name="condition">The condition to wait for.</param>
    /// <param name="maximumTicks">The final tick allowed for the condition.</param>
    /// <returns>Whether the condition held within the time limit.</returns>
    internal static bool AdvanceUntil(HeadlessMatch match, Func<bool> condition, int maximumTicks = 6000)
    {
        while (!condition() && match.CurrentTick < maximumTicks && !match.IsComplete)
        {
            match.AdvanceTick();
        }

        return condition();
    }

    /// <summary>Creates a fully operational building on a tile.</summary>
    /// <param name="definitionId">The building definition.</param>
    /// <param name="x">The anchor column.</param>
    /// <param name="y">The anchor row.</param>
    /// <param name="ownerId">The owning player slot.</param>
    /// <returns>The detached building for insertion into a test map.</returns>
    internal static Building CreateBuilding(int definitionId, int x, int y, int ownerId = PlayerId)
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(definitionId);
        return new Building(FixedVector2.FromPixels(x * MapTile.WidthInPixels, y * MapTile.HeightInPixels),
            definition.MaximumHitPoints, ownerId, definition.Id, definition.SpriteId)
        {
            State = StructureState.Operational,
        };
    }

    /// <summary>Adds an oil source with a stable identifier to keep source-ranking ties repeatable.</summary>
    /// <param name="level">The map template receiving the source.</param>
    /// <param name="x">The source column.</param>
    /// <param name="y">The source row.</param>
    private static void AddOil(GameLevel level, int x, int y)
    {
        var source = new OilPatch(FixedVector2.FromPixels(x * MapTile.WidthInPixels, y * MapTile.HeightInPixels), 0, 16,
            new Guid(x * 1000 + y, 0, 0, [1, 0, 0, 0, 0, 0, 0, 0xF1]));
        level.Map.AddEntity(source);
    }
}
