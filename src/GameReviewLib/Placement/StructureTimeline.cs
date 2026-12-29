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

using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using GameRecordingLib;
using GameRecordingLib.Records;
using Microsoft.Xna.Framework;

namespace GameReviewLib.Placement;

/// <summary>Reconstructs from a recording which structures stood when, where, and in which state.</summary>
/// <remarks>
/// <para>
/// The first snapshot lists the structures of the start; the events add every later change: built, deployed,
/// changed state, changed hands, removed.
/// </para>
/// <para>
/// The events carry only the tile. A structure's exact position therefore comes from a snapshot that shows it.
/// Without one, a built structure and a deployed extractor stand on the anchor position of their tile, because
/// the game aligns them to the footprint or the oil source; any other deployed structure, such as a headquarters,
/// stands on the corner of its tile, where its vehicle stood. All 1364 structures of 136 recorded matches follow
/// these rules.
/// </para>
/// </remarks>
internal sealed class StructureTimeline
{
    /// <summary>The entity classes that are structures for the placement rules.</summary>
    private static readonly HashSet<string> StructureKinds =
        [nameof(Building), nameof(Tower), nameof(Fence), nameof(TechBunker)];

    /// <summary>Creates a timeline from reconstructed structures.</summary>
    /// <param name="structures">Every structure of the match, in order of appearance.</param>
    private StructureTimeline(IReadOnlyList<RecordedStructure> structures) => Structures = structures;

    /// <summary>Gets every structure of the match, in order of appearance.</summary>
    internal IReadOnlyList<RecordedStructure> Structures { get; }

    /// <summary>Reconstructs the structures of a recorded match.</summary>
    /// <param name="recording">The recording.</param>
    /// <returns>The timeline.</returns>
    internal static StructureTimeline Create(MatchRecording recording)
    {
        var positions = new Dictionary<Guid, FixedVector2>();
        foreach (int tick in recording.SnapshotTicks)
        {
            foreach (EntitySnapshot entity in recording.ReadSnapshot(tick).Entities
                .Where(entity => StructureKinds.Contains(entity.Kind)))
            {
                positions.TryAdd(entity.Id, entity.Position);
            }
        }

        var standing = new Dictionary<Guid, PendingStructure>();
        var finished = new List<RecordedStructure>();
        if (recording.SnapshotTicks.Count > 0)
        {
            MatchSnapshot first = recording.ReadSnapshot(recording.SnapshotTicks.Min());
            foreach (EntitySnapshot entity in first.Entities.Where(entity => StructureKinds.Contains(entity.Kind)))
            {
                standing[entity.Id] = new PendingStructure(entity.Id, entity.Kind, entity.Owner,
                    entity.DefinitionId ?? 0, entity.Tile, false, first.Tick, entity.State);
            }
        }

        void End(Guid id, int tick)
        {
            if (standing.Remove(id, out PendingStructure? structure))
            {
                finished.Add(structure.Finish(tick, positions));
            }
        }

        foreach (RecordedEvent recorded in recording.Events)
        {
            switch (recorded)
            {
                case EntityCreatedEvent created when StructureKinds.Contains(created.Kind):
                    standing[created.Id] = new PendingStructure(created.Id, created.Kind, created.Owner,
                        created.DefinitionId, created.Tile, false, created.Tick, null);
                    break;

                case EntityTransformedEvent transformed:
                    End(transformed.Id, transformed.Tick);
                    if (StructureKinds.Contains(transformed.Kind))
                    {
                        standing[transformed.Id] = new PendingStructure(transformed.Id, transformed.Kind,
                            transformed.Owner, transformed.DefinitionId, transformed.Tile,
                            !StructureKinds.Contains(transformed.FromKind), transformed.Tick, null);
                    }

                    break;

                case StructureStateChangedEvent changed when standing.TryGetValue(changed.Id, out PendingStructure? structure):
                    structure.Change(changed.Tick, changed.From, changed.To);
                    break;

                case OwnerChangedEvent owner when standing.TryGetValue(owner.Id, out PendingStructure? structure):
                    End(owner.Id, owner.Tick);
                    standing[owner.Id] = structure.ChangeOwner(owner.To, owner.Tick);
                    break;

                case EntityRemovedEvent removed:
                    End(removed.Id, removed.Tick);
                    break;
            }
        }

        finished.AddRange(standing.Values.Select(structure => structure.Finish(null, positions)));
        return new StructureTimeline([.. finished.OrderBy(structure => structure.FirstTick)]);
    }

    /// <summary>Lists the structures standing at a tick.</summary>
    /// <param name="tick">The tick.</param>
    /// <returns>The standing structures.</returns>
    internal IEnumerable<RecordedStructure> StandingAt(int tick) => Structures.Where(structure => structure.StandsAt(tick));

    /// <summary>Lists the ticks at which a structure of one owner appeared, changed state, or disappeared.</summary>
    /// <param name="owner">The owning player slot.</param>
    /// <returns>The ticks in ascending order.</returns>
    internal IReadOnlyList<int> ChangeTicks(int owner) =>
        [.. Structures
            .Where(structure => structure.Owner == owner)
            .SelectMany(structure => structure.States.Select(change => (int?)change.Tick)
                .Append(structure.FirstTick)
                .Append(structure.EndTick))
            .OfType<int>()
            .Distinct()
            .Order()];

    /// <summary>A structure whose lifetime is still being read from the events.</summary>
    /// <param name="id">The entity identifier.</param>
    /// <param name="kind">The entity class.</param>
    /// <param name="owner">The owning player slot.</param>
    /// <param name="definitionId">The building definition.</param>
    /// <param name="tile">The tile its position lies inside.</param>
    /// <param name="deployed">Whether a vehicle turned into the structure.</param>
    /// <param name="firstTick">The first tick it stood.</param>
    /// <param name="state">Its known state at the first tick, or <see langword="null"/> when unknown.</param>
    private sealed class PendingStructure(Guid id, string kind, int owner, int definitionId, Point tile, bool deployed,
        int firstTick, StructureState? state)
    {
        private readonly List<StructureStateChange> _states = state is { } known ? [new(firstTick, known)] : [];

        /// <summary>Records a state change; the first one also tells the unknown initial state.</summary>
        /// <param name="tick">The tick of the change.</param>
        /// <param name="from">The previous state.</param>
        /// <param name="to">The new state.</param>
        internal void Change(int tick, StructureState from, StructureState to)
        {
            if (_states.Count == 0)
            {
                _states.Add(new StructureStateChange(firstTick, from));
            }

            _states.Add(new StructureStateChange(tick, to));
        }

        /// <summary>Continues the structure under another owner.</summary>
        /// <param name="newOwner">The new owner.</param>
        /// <param name="tick">The tick of the change.</param>
        /// <returns>The structure of the new owner.</returns>
        internal PendingStructure ChangeOwner(int newOwner, int tick) =>
            new(id, kind, newOwner, definitionId, tile, deployed, tick, _states.Count == 0 ? null : _states[^1].State);

        /// <summary>Completes the structure.</summary>
        /// <param name="endTick">The tick it disappeared, or <see langword="null"/> when it stood to the end.</param>
        /// <param name="positions">The exact positions the snapshots show.</param>
        /// <returns>The recorded structure.</returns>
        internal RecordedStructure Finish(int? endTick, IReadOnlyDictionary<Guid, FixedVector2> positions) =>
            new(id, kind, owner, definitionId, tile,
                positions.TryGetValue(id, out FixedVector2 position) ? position : EstimatePosition(),
                firstTick, endTick, _states.Count == 0 ? [new(firstTick, StructureState.Operational)] : _states);

        /// <summary>Derives the position from the tile, as the game places the structure.</summary>
        /// <returns>The world position.</returns>
        private FixedVector2 EstimatePosition()
        {
            var corner = FixedVector2.FromPixels(tile.X * MapTile.WidthInPixels, tile.Y * MapTile.HeightInPixels);
            if (!BuildingDefinitionCatalog.TryGet(definitionId, out BuildingDefinition? definition))
            {
                return corner;
            }

            return deployed && !definition.RequiresOilPatch
                ? corner
                : definition.Footprint.GetAnchorPosition(tile.X, tile.Y);
        }
    }
}
