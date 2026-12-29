/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotArgon.Managers.CampDefense;
using GameAi.AiBotArgon.Managers.Production;
using GameAi.AiBotArgon.Managers.Opening;
using GameAi.AiBotArgon.Perception;
using GameAi.BuildingPlacement.Common;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Tests;

/// <summary>Creates small headless matches with one prepared Argon player and one passive opponent.</summary>
/// <remarks>
/// The plain 128 × 128 map has two starts, (20, 20) for Argon and (100, 100) for the opponent. Each start has
/// three oil sources: one near the start, one further away inside the camp, and one about 32 tiles away
/// outside the camp. The opponent's sources therefore lie far away and around a visible enemy. With far oil,
/// Argon's start has a single source instead, 75 tiles away, too far for any headquarters site. With the cliff,
/// a cliff line descending to the south crosses the whole map at row <see cref="CliffRow"/>, below Argon's camp,
/// and leaves a narrow gap at <see cref="CliffGapColumns"/> as the only way down. With water, a band of deep water
/// across rows <see cref="WaterRows"/> divides both starts, as on an island map.
/// </remarks>
internal static class ArgonTestMatch
{
    /// <summary>The slot Argon controls.</summary>
    internal const int ArgonPlayerId = 1;

    /// <summary>The slot of the optional third player.</summary>
    internal const int ThirdPlayerId = ArgonPlayerId + 2;

    /// <summary>The number of oil sources on the map.</summary>
    internal const int OilSourceCount = 6;

    /// <summary>The row of the optional cliff line.</summary>
    internal const int CliffRow = 32;

    /// <summary>The columns of the gap in the optional cliff line.</summary>
    internal static readonly int[] CliffGapColumns = [30, 31, 32];

    /// <summary>The rows of the optional band of deep water between both starts.</summary>
    internal static readonly int[] WaterRows = [60, 61, 62, 63, 64, 65, 66, 67];

    /// <summary>Creates a prepared match.</summary>
    /// <param name="startingForce">The starting force of both players.</param>
    /// <param name="configurationId">The Argon configuration, or null for the default.</param>
    /// <param name="farOil">Whether Argon's start has only one source, too far away for a headquarters site.</param>
    /// <param name="cliff">Whether a cliff line with a narrow gap runs below Argon's camp.</param>
    /// <param name="argonFaction">The faction controlled by Argon.</param>
    /// <param name="extraDefenders">Additional combat vehicles placed before AI preparation.</param>
    /// <param name="airDefenders">Additional units able to hit aircraft, placed before AI preparation.</param>
    /// <param name="observer">An optional observer, for example one collecting Argon's decisions.</param>
    /// <param name="isRock">Selects the tiles that become impassable rock, or null for none.</param>
    /// <param name="fogOfWarMode">The visibility rule of the match.</param>
    /// <param name="tankDefenders">Additional slow tanks placed before AI preparation, for squads of mixed speed.</param>
    /// <param name="extraOil">Further oil sources, beyond the three near each start.</param>
    /// <param name="water">Whether a band of deep water divides both starts.</param>
    /// <param name="bunkers">Tiles of unopened technology bunkers.</param>
    /// <param name="resources">The resources every player starts with.</param>
    /// <param name="fieldTanks">The tiles of Argon tanks standing in the field, far from the camp.</param>
    /// <param name="resumeTicks">The ticks after which the match is saved and continued from the save.</param>
    /// <param name="skill">Argon's skill level.</param>
    /// <param name="thirdPlayer">
    /// Whether a third passive player, <see cref="ThirdPlayerId"/>, starts at the top right in a team of its own.
    /// </param>
    /// <param name="fullVision">
    /// Whether Argon sees the whole map; by default it does not under fog, for the tests of what it does there.
    /// </param>
    /// <returns>The match, whose creation has already prepared Argon.</returns>
    internal static HeadlessMatch Create(HeadlessStartingForce startingForce = HeadlessStartingForce.Standard,
        string? configurationId = null, bool farOil = false, bool cliff = false,
        GameSpriteFaction argonFaction = GameSpriteFaction.Remnants, int extraDefenders = 0,
        int airDefenders = 0, IMatchObserver? observer = null, Func<Point, bool>? isRock = null,
        MultiplayerFogOfWarMode fogOfWarMode = MultiplayerFogOfWarMode.Off, int tankDefenders = 0,
        IReadOnlyList<Point>? extraOil = null, bool water = false, IReadOnlyList<Point>? bunkers = null,
        int resources = HeadlessMatchSetup.DefaultResources, IReadOnlyList<Point>? fieldTanks = null,
        IReadOnlyList<int>? resumeTicks = null, MultiplayerAiSkill skill = MultiplayerAiSkill.Normal,
        bool thirdPlayer = false, bool? fullVision = null)
    {
        var level = new GameLevel(new GameMap(128, 128));
        for (int column = 0; water && column < level.Map.WidthInTiles; column++)
        {
            foreach (int row in WaterRows)
            {
                level.Map.Tiles[column, row].Terrain = TerrainAttribute.DeepWater;
            }
        }

        for (int row = 0; isRock is not null && row < level.Map.HeightInTiles; row++)
        {
            for (int column = 0; column < level.Map.WidthInTiles; column++)
            {
                if (isRock(new Point(column, row)))
                {
                    level.Map.Tiles[column, row].Terrain = TerrainAttribute.Impassable;
                }
            }
        }

        for (int column = 0; cliff && column < level.Map.WidthInTiles; column++)
        {
            if (!CliffGapColumns.Contains(column))
            {
                level.Map.Tiles[column, CliffRow].Terrain = TerrainAttribute.CliffSouth;
            }
        }

        foreach ((int x, int y) in new[] { (20, 20), (100, 100) })
        {
            level.AddStartPosition(new StartPosition { PosX = x * MapTile.WidthInPixels, PosY = y * MapTile.HeightInPixels });
            if (farOil && x < 64)
            {
                AddOil(level, x + 75, y);
                continue;
            }

            AddOil(level, x + 12, y + 6);
            AddOil(level, x - 4, y + 18);
            AddOil(level, x < 64 ? x + 32 : x - 32, y);
        }

        if (thirdPlayer)
        {
            level.AddStartPosition(new StartPosition { PosX = 100 * MapTile.WidthInPixels, PosY = 20 * MapTile.HeightInPixels });
        }

        foreach (Point source in extraOil ?? [])
        {
            AddOil(level, source.X, source.Y);
        }

        foreach (Point tile in bunkers ?? [])
        {
            var bunker = new TechBunker(FixedVector2.FromPixels(tile.X * MapTile.WidthInPixels,
                tile.Y * MapTile.HeightInPixels), 0, 18);
            bunker.RestorePersistentState(FixtureId(0x06, tile.X * 1000 + tile.Y));
            level.Map.AddEntity(bunker);
        }

        int defenderDefinitionId = CampBuildingSet.Resolve(argonFaction).LightAssaultVehicleDefinitionId;
        UnitDefinition defenderDefinition = UnitDefinitionCatalog.Get(defenderDefinitionId);
        for (int index = 0; index < extraDefenders; index++)
        {
            var defender = new Vehicle(FixedVector2.FromPixels(
                (14 + index % 6 * 3) * MapTile.WidthInPixels,
                (8 + index / 6 * 3) * MapTile.HeightInPixels),
                defenderDefinition.MaximumHitPoints, ArgonPlayerId,
                defenderDefinitionId, defenderDefinition.SpriteId);
            defender.RestorePersistentState(FixtureId(0x02, index));
            level.Map.AddEntity(defender);
        }

        int tankDefinitionId = CampBuildingSet.Resolve(argonFaction).TankVehicleDefinitionId;
        UnitDefinition tankDefinition = UnitDefinitionCatalog.Get(tankDefinitionId);
        for (int index = 0; index < tankDefenders; index++)
        {
            var tank = new Vehicle(FixedVector2.FromPixels(
                (14 + index % 6 * 3) * MapTile.WidthInPixels,
                (32 + index / 6 * 3) * MapTile.HeightInPixels),
                tankDefinition.MaximumHitPoints, ArgonPlayerId, tankDefinitionId, tankDefinition.SpriteId);
            tank.RestorePersistentState(FixtureId(0x04, index));
            level.Map.AddEntity(tank);
        }

        foreach ((Point tile, int index) in (fieldTanks ?? []).Select((tile, index) => (tile, index)))
        {
            var tank = new Vehicle(FixedVector2.FromPixels(tile.X * MapTile.WidthInPixels, tile.Y * MapTile.HeightInPixels),
                tankDefinition.MaximumHitPoints, ArgonPlayerId, tankDefinitionId, tankDefinition.SpriteId);
            tank.RestorePersistentState(FixtureId(0x05, index));
            level.Map.AddEntity(tank);
        }

        for (int index = 0; index < airDefenders; index++)
        {
            MobileEntity airDefender = CreateAirDefender(argonFaction,
                FixedVector2.FromPixels((14 + index * 3) * MapTile.WidthInPixels, 26 * MapTile.HeightInPixels));
            airDefender.RestorePersistentState(FixtureId(0x03, index));
            level.Map.AddEntity(airDefender);
        }

        List<HeadlessPlayerSetup> players =
        [
            new HeadlessPlayerSetup(ArgonPlayerId, argonFaction, teamId: 1, skill,
                new PlayerAiSelection(fullVision ?? fogOfWarMode == MultiplayerFogOfWarMode.Off
                    ? ArgonPlayerAiFactory.FactoryId : FoggedArgonFactory.FactoryId, configurationId)),
            new HeadlessPlayerSetup(ArgonPlayerId + 1, GameSpriteFaction.Mechanoids, teamId: 2),
        ];
        var startPositionIndices = new Dictionary<int, int> { [ArgonPlayerId] = 0, [ArgonPlayerId + 1] = 1 };
        if (thirdPlayer)
        {
            players.Add(new HeadlessPlayerSetup(ThirdPlayerId, GameSpriteFaction.Ashborn, teamId: 3));
            startPositionIndices[ThirdPlayerId] = 2;
        }

        return HeadlessMatch.Create(new HeadlessMatchSetup(level, players)
        {
            StartingForce = startingForce,
            FogOfWarMode = fogOfWarMode,
            Resources = resources,
            RandomSeed = 4711,
            StartPositionIndices = startPositionIndices,
            ResumeTicks = resumeTicks ?? [],
        }, observer);
    }

    /// <summary>Creates the cheapest unit of a faction that can damage aircraft, owned by Argon.</summary>
    private static MobileEntity CreateAirDefender(GameSpriteFaction faction, FixedVector2 position)
    {
        ProductionDefinition product = ProductionDefinitionCatalog.All
            .Where(candidate => candidate.Faction == faction &&
                candidate.Kind is (ProductionProductKind.Vehicle or ProductionProductKind.Infantry) &&
                CombatLoadoutResolver.TryResolve(candidate.DefinitionId, 0, out CombatDefinition? combat) &&
                CombatPower.CanDamageAir(combat))
            .OrderBy(candidate => candidate.Cost)
            .First();
        UnitDefinition definition = UnitDefinitionCatalog.Get(product.DefinitionId);
        return product.Kind == ProductionProductKind.Infantry
            ? new Infantry(position, definition.MaximumHitPoints, ArgonPlayerId,
                definition.DefinitionId, definition.SpriteId)
            : new Vehicle(position, definition.MaximumHitPoints, ArgonPlayerId,
                definition.DefinitionId, definition.SpriteId);
    }

    /// <summary>Advances a match by one think interval of Argon, so that Argon decides exactly once.</summary>
    internal static void AdvanceDecision(HeadlessMatch match)
    {
        for (int tick = 0; tick < Player(match).Profile.ThinkIntervalTicks; tick++)
        {
            match.AdvanceTick();
        }
    }

    /// <summary>Gets the Argon player of a match.</summary>
    internal static ArgonPlayerAi Player(HeadlessMatch match) => match.ComputerPlayers.OfType<ArgonPlayerAi>().Single();

    /// <summary>Gets the opening manager of the Argon player.</summary>
    internal static OpeningManager Opening(HeadlessMatch match) => Player(match).Commander.Managers.OfType<OpeningManager>().Single();

    /// <summary>Gets the production manager of the Argon player.</summary>
    internal static ProductionManager Production(HeadlessMatch match) => Player(match).Commander.Managers.OfType<ProductionManager>().Single();

    /// <summary>Adds a flying enemy aircraft at a tile.</summary>
    /// <returns>The aircraft.</returns>
    internal static Aircraft AddFlyingAircraft(HeadlessMatch match, Point tile)
    {
        ProductionDefinition product = ProductionDefinitionCatalog.All.First(candidate =>
            candidate.Faction == GameSpriteFaction.Mechanoids &&
            candidate.Kind == ProductionProductKind.Aircraft &&
            CombatDefinitionCatalog.TryGet(candidate.DefinitionId, out CombatDefinition? combat) &&
            combat.IsArmed && combat.HasUsableRange);
        UnitDefinition definition = UnitDefinitionCatalog.Get(product.DefinitionId);
        var aircraft = new Aircraft(AiGeometry.GetPosition(tile), definition.MaximumHitPoints,
            ArgonPlayerId + 1, definition.DefinitionId, definition.SpriteId);
        aircraft.EnterFlightState(AircraftFlightState.Flying);
        match.State.Map.AddEntity(aircraft);
        return aircraft;
    }

    /// <summary>Checks whether a unit definition carries a weapon that damages aircraft.</summary>
    internal static bool CanDamageAir(int definitionId) =>
        CombatLoadoutResolver.TryResolve(definitionId, 0, out CombatDefinition? combat) &&
        CombatPower.CanDamageAir(combat);

    /// <summary>Adds one oil source at a tile.</summary>
    private static void AddOil(GameLevel level, int x, int y)
    {
        var oilPatch = new OilPatch(FixedVector2.FromPixels(x * MapTile.WidthInPixels, y * MapTile.HeightInPixels), 0, 16);

        // A fixed identifier keeps every match of a test identical, also where Argon orders entities by identifier.
        oilPatch.RestorePersistentState(FixtureId(0x01, x * 1000 + y));
        level.Map.AddEntity(oilPatch);
    }

    /// <summary>Creates a stable entity identifier for a fixture entity.</summary>
    /// <param name="kind">A byte separating the kinds of fixture entities.</param>
    /// <param name="index">The index of the entity within its kind.</param>
    /// <returns>The identifier.</returns>
    internal static Guid FixtureId(byte kind, int index) =>
        new(index, 0, 0, [kind, 0, 0, 0, 0, 0, 0, 0xF1]);
}
