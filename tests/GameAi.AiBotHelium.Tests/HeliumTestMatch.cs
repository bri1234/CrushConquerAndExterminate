/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Ai;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;

namespace GameAi.AiBotHelium.Tests;

/// <summary>Chooses the terrain of a test map.</summary>
public enum HeliumTestMap
{
    /// <summary>Open ground everywhere.</summary>
    Open,

    /// <summary>A band of deep water across rows <see cref="HeliumTestMatch.WaterRows"/> divides both starts.</summary>
    Divided,

    /// <summary>
    /// A cliff line descending to the south crosses the map at row <see cref="HeliumTestMatch.CliffRow"/>,
    /// below Helium's camp, with a narrow gap at <see cref="HeliumTestMatch.CliffGapColumns"/> as the only way down.
    /// </summary>
    Cliff,

    /// <summary>
    /// The water band of <see cref="Divided"/> plus a cliff line at row
    /// <see cref="HeliumTestMatch.BackCliffRow"/> behind the opponent's camp, with a gap at
    /// <see cref="HeliumTestMatch.CliffGapColumns"/>, so the opponent's island has a back region.
    /// </summary>
    Island,
}

/// <summary>Creates small headless matches with one Helium player and one opponent.</summary>
/// <remarks>
/// The 128 × 128 map has two starts, (20, 20) for Helium and (100, 100) for the opponent, each
/// with two oil sources nearby and a third one 32 tiles away. The opponent is passive unless it is
/// Helium as well.
/// </remarks>
internal static class HeliumTestMatch
{
    /// <summary>The slot Helium controls.</summary>
    internal const int HeliumPlayerId = 1;

    /// <summary>The slot of the opponent.</summary>
    internal const int OpponentPlayerId = 2;

    /// <summary>The rows of the water band of a divided map.</summary>
    internal static readonly int[] WaterRows = [60, 61, 62, 63, 64, 65, 66, 67];

    /// <summary>The row of the cliff line of a cliff map.</summary>
    internal const int CliffRow = 32;

    /// <summary>The columns of the gap in the cliff line.</summary>
    internal static readonly int[] CliffGapColumns = [30, 31, 32];

    /// <summary>The row of the cliff line behind the opponent's camp on an island map.</summary>
    internal const int BackCliffRow = 112;

    /// <summary>Creates a prepared match.</summary>
    /// <param name="heliumFaction">The faction controlled by Helium.</param>
    /// <param name="opponentFaction">The faction of the opponent.</param>
    /// <param name="startingForce">The starting force of both players.</param>
    /// <param name="heliumOpponent">Whether Helium controls the opponent too.</param>
    /// <param name="map">The terrain of the map.</param>
    /// <param name="opponentAi">The computer player of the opponent, overriding <paramref name="heliumOpponent"/>.</param>
    /// <param name="skill">The skill level of Helium's slot.</param>
    /// <returns>The match, whose creation has already prepared Helium.</returns>
    internal static HeadlessMatch Create(
        GameSpriteFaction heliumFaction = GameSpriteFaction.Remnants,
        GameSpriteFaction opponentFaction = GameSpriteFaction.Mechanoids,
        HeadlessStartingForce startingForce = HeadlessStartingForce.Standard,
        bool heliumOpponent = false,
        HeliumTestMap map = HeliumTestMap.Open,
        PlayerAiSelection? opponentAi = null,
        MultiplayerAiSkill skill = MultiplayerAiSkill.Normal)
    {
        var level = new GameLevel(new GameMap(128, 128));
        int[] waterRows = map is HeliumTestMap.Divided or HeliumTestMap.Island ? WaterRows : [];
        for (int column = 0; column < level.Map.WidthInTiles; column++)
        {
            foreach (int row in waterRows)
            {
                level.Map.Tiles[column, row].Terrain = TerrainAttribute.DeepWater;
            }

            if (map == HeliumTestMap.Cliff && !CliffGapColumns.Contains(column))
            {
                level.Map.Tiles[column, CliffRow].Terrain = TerrainAttribute.CliffSouth;
            }

            if (map == HeliumTestMap.Island && !CliffGapColumns.Contains(column))
            {
                level.Map.Tiles[column, BackCliffRow].Terrain = TerrainAttribute.CliffSouth;
            }
        }

        foreach ((int x, int y) in new[] { (20, 20), (100, 100) })
        {
            level.AddStartPosition(new StartPosition { PosX = x * MapTile.WidthInPixels, PosY = y * MapTile.HeightInPixels });
            AddOil(level, x + 12, y + 6);
            AddOil(level, x - 4, y + 18);
            AddOil(level, x < 64 ? x + 32 : x - 32, y);
        }

        var helium = new PlayerAiSelection(HeliumPlayerAiFactory.FactoryId, null);
        return HeadlessMatch.Create(new HeadlessMatchSetup(level,
        [
            new HeadlessPlayerSetup(HeliumPlayerId, heliumFaction, teamId: 1, skill, aiSelection: helium),
            new HeadlessPlayerSetup(OpponentPlayerId, opponentFaction, teamId: 2,
                aiSelection: opponentAi ?? (heliumOpponent ? helium : null)),
        ])
        {
            StartingForce = startingForce,
            RandomSeed = 4711,
            StartPositionIndices = new Dictionary<int, int> { [HeliumPlayerId] = 0, [OpponentPlayerId] = 1 },
        });
    }

    /// <summary>Advances a match by one think interval of Helium, so that Helium decides exactly once.</summary>
    /// <param name="match">The running match.</param>
    internal static void AdvanceDecision(HeadlessMatch match)
    {
        for (int tick = 0; tick < Player(match).Profile.ThinkIntervalTicks; tick++)
        {
            match.AdvanceTick();
        }
    }

    /// <summary>Gets the Helium player of the first slot.</summary>
    /// <param name="match">The running match.</param>
    /// <returns>The Helium player.</returns>
    internal static HeliumPlayerAi Player(HeadlessMatch match) =>
        match.ComputerPlayers.OfType<HeliumPlayerAi>().Single(player => player.PlayerId == HeliumPlayerId);

    /// <summary>Adds a finished vehicle of a player at a tile.</summary>
    /// <param name="match">The running match.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <param name="definitionId">The vehicle definition.</param>
    /// <param name="column">The tile column.</param>
    /// <param name="row">The tile row.</param>
    internal static void AddVehicle(HeadlessMatch match, int ownerId, int definitionId, int column, int row)
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(definitionId);
        var vehicle = new Vehicle(
            FixedVector2.FromPixels(column * MapTile.WidthInPixels + MapTile.WidthInPixels / 2, row * MapTile.HeightInPixels + MapTile.HeightInPixels / 2),
            definition.MaximumHitPoints,
            ownerId,
            definitionId,
            definition.SpriteId);
        vehicle.RestorePersistentState(CreateId(ownerId, definitionId, column, row));
        match.State.Map.AddEntity(vehicle);
    }

    /// <summary>Adds a parked aircraft of a player at a tile.</summary>
    /// <param name="match">The running match.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <param name="definitionId">The aircraft definition.</param>
    /// <param name="column">The tile column.</param>
    /// <param name="row">The tile row.</param>
    internal static void AddAircraft(HeadlessMatch match, int ownerId, int definitionId, int column, int row)
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(definitionId);
        var aircraft = new Aircraft(
            FixedVector2.FromPixels(column * MapTile.WidthInPixels + MapTile.WidthInPixels / 2, row * MapTile.HeightInPixels + MapTile.HeightInPixels / 2),
            definition.MaximumHitPoints,
            ownerId,
            definitionId,
            definition.SpriteId);
        aircraft.RestorePersistentState(CreateId(ownerId, definitionId, column, row));
        match.State.Map.AddEntity(aircraft);
    }

    /// <summary>Adds one oil source at a tile.</summary>
    /// <param name="level">The level being built.</param>
    /// <param name="x">The tile column.</param>
    /// <param name="y">The tile row.</param>
    private static void AddOil(GameLevel level, int x, int y) =>
        level.Map.AddEntity(new OilPatch(FixedVector2.FromPixels(x * MapTile.WidthInPixels, y * MapTile.HeightInPixels), 0, 16, CreateId(0, 0, x, y)));

    /// <summary>
    /// Creates the identifier of an entity a test places, derived from what it is and where it
    /// stands, so that a test match plays the same way in every run.
    /// </summary>
    /// <param name="ownerId">The owning player, 0 for an oil source.</param>
    /// <param name="definitionId">The definition, 0 for an oil source.</param>
    /// <param name="column">The tile column.</param>
    /// <param name="row">The tile row.</param>
    /// <returns>The identifier; its last bytes spell TESTENTY, which no game identifier uses.</returns>
    /// <remarks>
    /// The game creates random identifiers for entities built outside a match, and it processes
    /// entities in identifier order, so random identifiers let the outcome of a test vary.
    /// </remarks>
    private static Guid CreateId(int ownerId, int definitionId, int column, int row) =>
        new(ownerId << 16 | definitionId, (short)column, (short)row, "TESTENTY"u8.ToArray());
}
