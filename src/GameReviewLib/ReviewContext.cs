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

using System.Globalization;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Headless;
using GameCoreLib.Production;
using GameRecordingLib;
using GameRecordingLib.Records;
using GameReviewLib.Placement;
using Microsoft.Xna.Framework;

namespace GameReviewLib;

/// <summary>A time-series sample of one player.</summary>
/// <param name="Tick">The sampled tick.</param>
/// <param name="Player">The player's part of the sample.</param>
internal sealed record PlayerTick(int Tick, PlayerSample Player);

/// <summary>
/// Everything the checks need about one reviewed player, read once from the recording.
/// </summary>
internal sealed class ReviewContext
{
    /// <summary>The structures of the recording, once reconstructed.</summary>
    private StructureTimeline? _structures;

    /// <summary>The defense of the player's camp, once evaluated.</summary>
    private DefenseReview? _defense;

    /// <summary>Creates the context of one player.</summary>
    /// <param name="recording">The recorded match.</param>
    /// <param name="playerId">The reviewed player.</param>
    /// <param name="thresholds">The trigger thresholds.</param>
    internal ReviewContext(MatchRecording recording, int playerId, ReviewThresholds thresholds)
    {
        Recording = recording;
        PlayerId = playerId;
        Thresholds = thresholds;
        Player = recording.Setup.Match.Players.Single(player => player.PlayerId == playerId);
        Samples = recording.Samples
            .Select(sample => new PlayerTick(sample.Tick, sample.Players.Single(player => player.PlayerId == playerId)))
            .ToArray();
        StartTile = recording.Setup.StartPositions.Single(start => start.PlayerId == playerId).Tile;
        HeadquartersTile = recording.Events
            .OfType<EntityTransformedEvent>()
            .Where(transform => transform.Owner == playerId &&
                AiDeployableVehicles.IsMobileHeadquarters(transform.FromDefinitionId))
            .Select(transform => (Point?)transform.Tile)
            .FirstOrDefault() ?? StartTile;
        EnemyPlayerIds = recording.Setup.Match.Players
            .Where(player => player.TeamId != Player.TeamId)
            .Select(player => player.PlayerId)
            .ToHashSet();
        EnemyStartTiles = recording.Setup.StartPositions
            .Where(start => EnemyPlayerIds.Contains(start.PlayerId))
            .Select(start => start.Tile)
            .ToArray();
    }

    /// <summary>Gets the recorded match.</summary>
    internal MatchRecording Recording { get; }

    /// <summary>Gets the reviewed player.</summary>
    internal int PlayerId { get; }

    /// <summary>Gets the trigger thresholds.</summary>
    internal ReviewThresholds Thresholds { get; }

    /// <summary>Gets the player's setup.</summary>
    internal HeadlessPlayerMetadata Player { get; }

    /// <summary>Gets the player's part of every time-series sample.</summary>
    internal IReadOnlyList<PlayerTick> Samples { get; }

    /// <summary>Gets the player's start tile.</summary>
    internal Point StartTile { get; }

    /// <summary>Gets the tile of the deployed headquarters, or the start tile without one.</summary>
    internal Point HeadquartersTile { get; }

    /// <summary>Gets the players of the other teams.</summary>
    internal IReadOnlySet<int> EnemyPlayerIds { get; }

    /// <summary>Gets the start tiles of every enemy.</summary>
    internal IReadOnlyList<Point> EnemyStartTiles { get; }

    /// <summary>Gets the last recorded tick.</summary>
    internal int LastTick => Recording.LastTick;

    /// <summary>Gets the structures of the recording, reconstructed when a check first needs them.</summary>
    internal StructureTimeline Structures => _structures ??= StructureTimeline.Create(Recording);

    /// <summary>Gets the defense of the player's camp, evaluated when a check first needs it.</summary>
    internal DefenseReview Defense => _defense ??= DefenseReview.Create(this);

    /// <summary>Gets the recorded events of one type.</summary>
    /// <typeparam name="T">The event type.</typeparam>
    /// <returns>The events in file order.</returns>
    internal IEnumerable<T> Events<T>()
        where T : RecordedEvent =>
        Recording.Events.OfType<T>();

    /// <summary>Gets the decisions the player explained.</summary>
    /// <returns>The decision lines in file order.</returns>
    internal IEnumerable<AiDecisionLine> Decisions() =>
        Recording.AiLines.OfType<AiDecisionLine>().Where(line => line.PlayerId == PlayerId);

    /// <summary>Creates a finding of this player.</summary>
    /// <param name="check">The check name.</param>
    /// <param name="category">The section of the check.</param>
    /// <param name="severity">The preliminary severity.</param>
    /// <param name="tick">The start of the symptom.</param>
    /// <param name="endTick">The end of the symptom, or <see langword="null"/> when it lasts until the end.</param>
    /// <param name="summary">One sentence with the measured numbers.</param>
    /// <param name="evidence">The measured values.</param>
    /// <returns>The finding.</returns>
    internal TriggerFinding Finding(string check, string category, TriggerSeverity severity, int tick, int? endTick,
        string summary, Dictionary<string, object?> evidence) =>
        new(check, category, severity, PlayerId, tick, endTick, summary, evidence);

    /// <summary>Gets the construction time of a building at the match's building speed.</summary>
    /// <param name="definitionId">The building definition.</param>
    /// <returns>The nominal ticks, or <see langword="null"/> for an unknown definition.</returns>
    internal int? NominalBuildTicks(int definitionId) =>
        BuildingDefinitionCatalog.TryGet(definitionId, out BuildingDefinition? definition)
            ? definition.ConstructionDurationTicks / Math.Max(1, Recording.Setup.Match.BuildingSpeedMultiplier)
            : null;

    /// <summary>Gets the cheapest product a producer can make without upgrades for this player's faction.</summary>
    /// <param name="producerDefinitionId">The producing structure.</param>
    /// <returns>The cost, or <see langword="null"/> when the producer has no such product.</returns>
    internal int? CheapestProductCost(int producerDefinitionId) =>
        ProductionDefinitionCatalog.All
            .Where(product => product.ProducerDefinitionId == producerDefinitionId &&
                product.Faction == Player.Faction && product.RequiredUpgradeLevel == 0)
            .Select(product => (int?)product.Cost)
            .Min();

    /// <summary>Gets whether a building definition accepts oil deliveries.</summary>
    /// <param name="definitionId">The building definition.</param>
    /// <returns>Whether it is a power station.</returns>
    internal static bool IsPowerStation(int definitionId) =>
        BuildingDefinitionCatalog.TryGet(definitionId, out BuildingDefinition? definition) &&
        definition.AcceptsOilDeliveries;

    /// <summary>Gets whether a building definition stands on an oil source.</summary>
    /// <param name="definitionId">The building definition.</param>
    /// <returns>Whether it is an extractor.</returns>
    internal static bool IsExtractor(int definitionId) =>
        BuildingDefinitionCatalog.TryGet(definitionId, out BuildingDefinition? definition) &&
        definition.RequiresOilPatch;

    /// <summary>Gets whether a unit definition carries a weapon.</summary>
    /// <param name="definitionId">The unit definition.</param>
    /// <returns>Whether the unit is armed.</returns>
    internal static bool IsArmedUnit(int definitionId) =>
        UnitDefinitionCatalog.TryGet(definitionId, out _) &&
        CombatLoadoutResolver.TryResolve(definitionId, 0, out CombatDefinition? combat) && combat.IsArmed;

    /// <summary>Gets the straight-line distance between two tiles.</summary>
    /// <param name="first">The first tile.</param>
    /// <param name="second">The second tile.</param>
    /// <returns>The distance in tiles.</returns>
    internal static double Distance(Point first, Point second) =>
        Math.Round(Vector2.Distance(first.ToVector2(), second.ToVector2()), 1);

    /// <summary>Formats a tick as game time.</summary>
    /// <param name="tick">The tick.</param>
    /// <returns>The time as <c>m:ss</c>.</returns>
    internal static string Time(int tick)
    {
        int seconds = tick / 20;
        return string.Create(CultureInfo.InvariantCulture, $"{seconds / 60}:{seconds % 60:D2}");
    }
}
