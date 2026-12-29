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

using GameCoreLib.Docking;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Navigation;

namespace GameCoreLib.Economy;

/// <summary>
/// Chooses the oil extractor and the power station one tanker shuttles between.
/// </summary>
internal sealed class TankerRouteAssignmentPlanner
{
    /// <summary>Fixed-point shift applied to tile distances.</summary>
    private const int DistanceShift = 8;

    /// <summary>The divisor that turns twelve tiles into one assigned-tanker penalty.</summary>
    private const int DistanceDivisor = 12;

    /// <summary>The cost of every assigned tanker beyond the first.</summary>
    private const int AssignedTankerPenalty = 0x100;

    private readonly GameMap _map;
    private readonly DockingPositionResolver _dockingResolver;
    private readonly Dictionary<(Guid Tanker, Guid Structure), bool> _reachableStructures = [];

    /// <summary>
    /// Creates a planner for one current map state.
    /// </summary>
    /// <param name="map">The map containing the candidate structures.</param>
    /// <param name="dockingResolver">The shared resolver of the docking geometry.</param>
    internal TankerRouteAssignmentPlanner(
        GameMap map,
        DockingPositionResolver dockingResolver)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(dockingResolver);
        _map = map;
        _dockingResolver = dockingResolver;
    }

    /// <summary>
    /// Drops the reachability results of the previous tick.
    /// </summary>
    /// <remarks>
    /// Reachability costs one pathfinder run per structure. Tankers do not move while this system
    /// runs, so one result per tanker and structure stays valid for the complete tick. Without the
    /// cache a tanker that is cut off from every structure would run the pathfinder over all
    /// candidate pairs again in every single tick.
    /// </remarks>
    internal void BeginTick() => _reachableStructures.Clear();

    /// <summary>
    /// Completes the shuttle of a tanker by choosing every half that is missing or unusable.
    /// </summary>
    /// <param name="tanker">The automatically operating tanker.</param>
    /// <param name="buildings">The structures of the current tick indexed by identifier.</param>
    /// <param name="registry">The docking registry supplying and receiving the assignment counts.</param>
    internal void EnsureShuttle(
        Vehicle tanker,
        IReadOnlyDictionary<Guid, Building> buildings,
        TankerDockingRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(tanker);
        ArgumentNullException.ThrowIfNull(buildings);
        ArgumentNullException.ThrowIfNull(registry);
        Building? extractor = GetUsableStructure(
            tanker,
            tanker.AutomaticOilExtractorId,
            powerStation: false,
            buildings);
        Building? powerStation = GetUsableStructure(
            tanker,
            tanker.AutomaticPowerStationId,
            powerStation: true,
            buildings);
        if (extractor is not null && powerStation is not null)
        {
            return;
        }

        // Forget an unusable half before looking for a replacement. Keeping it would send the
        // tanker back to a drained or lost structure for as long as no replacement exists.
        ApplyShuttle(tanker, registry, extractor?.Id, powerStation?.Id);
        if (tanker.TankerControlMode == TankerControlMode.ExplicitRoute)
        {
            return;
        }

        Point tankerCell = UnitNavigationGrid.GetCell(tanker.Position);
        if (extractor is null && powerStation is null)
        {
            ChooseCompletePair(tanker, registry, tankerCell);
            return;
        }

        if (extractor is null)
        {
            ChooseSingleStructure(tanker, registry, tankerCell, powerStation!, powerStation: false);
            return;
        }

        ChooseSingleStructure(tanker, registry, tankerCell, extractor, powerStation: true);
    }

    /// <summary>
    /// Removes one structure from the shuttle of a tanker after it turned out to be unusable.
    /// </summary>
    /// <param name="tanker">The tanker owning the shuttle.</param>
    /// <param name="structureId">The structure to remove.</param>
    /// <param name="registry">The docking registry holding the assignment counts.</param>
    internal static void DropStructure(
        Vehicle tanker,
        Guid structureId,
        TankerDockingRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(tanker);
        ArgumentNullException.ThrowIfNull(registry);
        if (tanker.AutomaticOilExtractorId == structureId)
        {
            ApplyShuttle(tanker, registry, null, tanker.AutomaticPowerStationId);
        }
        else if (tanker.AutomaticPowerStationId == structureId)
        {
            ApplyShuttle(tanker, registry, tanker.AutomaticOilExtractorId, null);
        }
    }

    /// <summary>
    /// Chooses both halves of a shuttle by the combined cost of the complete round trip.
    /// </summary>
    /// <param name="tanker">The tanker without any usable structure.</param>
    /// <param name="registry">The docking registry holding the assignment counts.</param>
    /// <param name="tankerCell">The current cell of the tanker.</param>
    private void ChooseCompletePair(
        Vehicle tanker,
        TankerDockingRegistry registry,
        Point tankerCell)
    {
        List<StructureCandidate> extractors = CollectCandidates(tanker, powerStation: false);
        List<StructureCandidate> powerStations = CollectCandidates(tanker, powerStation: true);
        if (extractors.Count == 0 || powerStations.Count == 0)
        {
            // A tanker can serve one endpoint even when the other is unavailable.
            if (extractors.Count != 0)
            {
                ChooseIndependentStructure(tanker, registry, tankerCell, extractors, powerStation: false);
            }
            else if (powerStations.Count != 0)
            {
                ChooseIndependentStructure(tanker, registry, tankerCell, powerStations, powerStation: true);
            }

            return;
        }

        var pairs = new List<(long Cost, StructureCandidate Extractor, StructureCandidate PowerStation)>();
        foreach (StructureCandidate extractor in extractors)
        {
            foreach (StructureCandidate powerStation in powerStations)
            {
                long cost =
                    GetTravelCost(tankerCell, extractor.ApproachCell) +
                    GetTravelCost(extractor.ApproachCell, powerStation.ApproachCell) +
                    GetLoadCost(registry, extractor.Structure.Id) +
                    GetLoadCost(registry, powerStation.Structure.Id);
                pairs.Add((cost, extractor, powerStation));
            }
        }

        foreach ((long _, StructureCandidate extractor, StructureCandidate powerStation) in pairs
            .OrderBy(pair => pair.Cost)
            .ThenBy(pair => pair.Extractor.Structure.Id)
            .ThenBy(pair => pair.PowerStation.Structure.Id))
        {
            if (CanReachStructure(tanker, extractor.Structure) &&
                CanReachStructure(tanker, powerStation.Structure))
            {
                ApplyShuttle(tanker, registry, extractor.Structure.Id, powerStation.Structure.Id);
                return;
            }
        }
    }

    /// <summary>
    /// Chooses one half of a shuttle without a counterpart to rate the round trip against.
    /// </summary>
    /// <param name="tanker">The tanker owning the shuttle.</param>
    /// <param name="registry">The docking registry holding the assignment counts.</param>
    /// <param name="tankerCell">The current cell of the tanker.</param>
    /// <param name="candidates">The candidates of the chosen structure kind.</param>
    /// <param name="powerStation">Whether the candidates are power stations.</param>
    private void ChooseIndependentStructure(
        Vehicle tanker,
        TankerDockingRegistry registry,
        Point tankerCell,
        List<StructureCandidate> candidates,
        bool powerStation)
    {
        foreach (StructureCandidate candidate in candidates
            .Select(candidate => (
                Candidate: candidate,
                Cost: GetTravelCost(tankerCell, candidate.ApproachCell) +
                    GetLoadCost(registry, candidate.Structure.Id)))
            .OrderBy(entry => entry.Cost)
            .ThenBy(entry => entry.Candidate.Structure.Id)
            .Select(entry => entry.Candidate))
        {
            if (!CanReachStructure(tanker, candidate.Structure))
            {
                continue;
            }

            ApplyShuttle(
                tanker,
                registry,
                powerStation ? tanker.AutomaticOilExtractorId : candidate.Structure.Id,
                powerStation ? candidate.Structure.Id : tanker.AutomaticPowerStationId);
            return;
        }
    }

    /// <summary>
    /// Chooses the missing half of a shuttle whose other half is still usable.
    /// </summary>
    /// <param name="tanker">The tanker owning the shuttle.</param>
    /// <param name="registry">The docking registry holding the assignment counts.</param>
    /// <param name="tankerCell">The current cell of the tanker.</param>
    /// <param name="retained">The half that stays part of the shuttle.</param>
    /// <param name="powerStation">Whether the missing half is a power station.</param>
    private void ChooseSingleStructure(
        Vehicle tanker,
        TankerDockingRegistry registry,
        Point tankerCell,
        Building retained,
        bool powerStation)
    {
        if (!_dockingResolver.TryResolveActiveTarget(
                tanker,
                retained,
                out DockingPositions retainedPositions))
        {
            return;
        }

        Point retainedCell = UnitNavigationGrid.GetCell(retainedPositions.ApproachPosition);
        foreach (StructureCandidate candidate in CollectCandidates(tanker, powerStation)
            .Select(candidate => (
                Candidate: candidate,
                Cost: GetTravelCost(tankerCell, candidate.ApproachCell) +
                    GetTravelCost(retainedCell, candidate.ApproachCell) +
                    GetLoadCost(registry, candidate.Structure.Id)))
            .OrderBy(entry => entry.Cost)
            .ThenBy(entry => entry.Candidate.Structure.Id)
            .Select(entry => entry.Candidate))
        {
            if (!CanReachStructure(tanker, candidate.Structure))
            {
                continue;
            }

            ApplyShuttle(
                tanker,
                registry,
                powerStation ? retained.Id : candidate.Structure.Id,
                powerStation ? candidate.Structure.Id : retained.Id);
            return;
        }
    }

    /// <summary>
    /// Stores a new shuttle and keeps the assignment counts of the registry in step.
    /// </summary>
    /// <param name="tanker">The tanker receiving the shuttle.</param>
    /// <param name="registry">The docking registry holding the assignment counts.</param>
    /// <param name="oilExtractorId">The new oil extractor half.</param>
    /// <param name="powerStationId">The new power station half.</param>
    private static void ApplyShuttle(
        Vehicle tanker,
        TankerDockingRegistry registry,
        Guid? oilExtractorId,
        Guid? powerStationId)
    {
        if (tanker.AutomaticOilExtractorId != oilExtractorId)
        {
            registry.RemoveAssignment(tanker.AutomaticOilExtractorId);
            registry.AddAssignment(oilExtractorId);
        }

        if (tanker.AutomaticPowerStationId != powerStationId)
        {
            registry.RemoveAssignment(tanker.AutomaticPowerStationId);
            registry.AddAssignment(powerStationId);
        }

        tanker.AssignTankerShuttle(oilExtractorId, powerStationId);
    }

    /// <summary>
    /// Collects every structure of one kind this tanker may currently serve.
    /// </summary>
    /// <param name="tanker">The tanker looking for a structure.</param>
    /// <param name="powerStation">Whether to collect power stations instead of oil extractors.</param>
    /// <returns>The usable structures with their approach cells.</returns>
    private List<StructureCandidate> CollectCandidates(Vehicle tanker, bool powerStation)
    {
        int definitionId = TankerTargetPolicy.GetCompatibleStructureDefinitionId(
            tanker,
            powerStation);
        var candidates = new List<StructureCandidate>();
        foreach (Building building in _map.Entities.OfType<Building>())
        {
            if (building.DefinitionId != definitionId ||
                !IsUsable(tanker, building, powerStation) ||
                !_dockingResolver.TryResolveActiveTarget(
                    tanker,
                    building,
                    out DockingPositions positions))
            {
                continue;
            }

            candidates.Add(new StructureCandidate(
                building,
                UnitNavigationGrid.GetCell(positions.ApproachPosition)));
        }

        return candidates;
    }

    /// <summary>
    /// Resolves one half of a shuttle and rejects it once it can no longer serve the tanker.
    /// </summary>
    /// <param name="tanker">The tanker owning the shuttle.</param>
    /// <param name="structureId">The stored structure, when present.</param>
    /// <param name="powerStation">Whether the half is the power station.</param>
    /// <param name="buildings">The structures of the current tick indexed by identifier.</param>
    /// <returns>The usable structure, or <see langword="null"/> when it must be replaced.</returns>
    private static Building? GetUsableStructure(
        Vehicle tanker,
        Guid? structureId,
        bool powerStation,
        IReadOnlyDictionary<Guid, Building> buildings)
    {
        if (structureId is not Guid id ||
            !buildings.TryGetValue(id, out Building? building) ||
            !IsUsable(tanker, building, powerStation))
        {
            return null;
        }

        return building;
    }

    /// <summary>
    /// Gets whether a structure can currently serve one tanker.
    /// </summary>
    /// <param name="tanker">The tanker to serve.</param>
    /// <param name="building">The prospective structure.</param>
    /// <param name="powerStation">Whether the structure must be a power station.</param>
    /// <returns>Whether the structure is owned, operational, and stocked.</returns>
    private static bool IsUsable(Vehicle tanker, Building building, bool powerStation) =>
        building.OwnerId == tanker.OwnerId &&
        building.State == StructureState.Operational &&
        !building.IsDestroyed &&
        TankerTargetPolicy.IsPowerStation(tanker, building) == powerStation &&
        TankerTargetPolicy.IsCompatible(tanker, building) &&
        (powerStation || building.OilContent > 0);

    /// <summary>
    /// Gets whether navigation reaches the approach cell of a structure, once per tick.
    /// </summary>
    /// <param name="tanker">The tanker looking for a route.</param>
    /// <param name="structure">The rated structure.</param>
    /// <returns>Whether the tanker can currently drive to the entrance.</returns>
    private bool CanReachStructure(Vehicle tanker, Building structure)
    {
        (Guid, Guid) key = (tanker.Id, structure.Id);
        if (!_reachableStructures.TryGetValue(key, out bool isReachable))
        {
            isReachable = _dockingResolver.TryResolve(tanker, structure, out _);
            _reachableStructures[key] = isReachable;
        }

        return isReachable;
    }

    /// <summary>Converts tile distance to fixed-point travel cost.</summary>
    /// <param name="first">The first cell.</param>
    /// <param name="second">The second cell.</param>
    /// <returns>The non-negative travel cost.</returns>
    private static long GetTravelCost(Point first, Point second)
    {
        long distance = Math.Abs((long)first.X - second.X) + Math.Abs((long)first.Y - second.Y);
        return (distance << DistanceShift) / DistanceDivisor;
    }

    /// <summary>
    /// Gets the penalty of a structure that already serves other tankers.
    /// </summary>
    /// <param name="registry">The docking registry holding the assignment counts.</param>
    /// <param name="structureId">The rated structure.</param>
    /// <returns>The non-negative load penalty.</returns>
    private static long GetLoadCost(TankerDockingRegistry registry, Guid structureId) =>
        (long)Math.Max(0, registry.GetAssignedTankerCount(structureId) - 1) * AssignedTankerPenalty;

    /// <summary>
    /// Pairs one candidate structure with the approach cell used for rating it.
    /// </summary>
    /// <param name="Structure">The candidate structure.</param>
    /// <param name="ApproachCell">The approach cell of its tanker entrance.</param>
    private readonly record struct StructureCandidate(Building Structure, Point ApproachCell);
}
