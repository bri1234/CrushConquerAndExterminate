/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotNeon.Managers.Opening;
using GameAi.BuildingPlacement.CampLayout;
using GameAi.BuildingPlacement.Common;
using GameAi.BuildingPlacement.Opening;
using GameAi.EconomyModel.Game;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Numerics;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotNeon.Managers.Economy;

/// <summary>Uses Argon's shared camp layout and clearance for neural construction decisions.</summary>
/// <param name="opening">The owner of the selected camp site and terrain regions.</param>
public sealed partial class NeonBuildingPlacement(OpeningManager opening) : IGameEconomyBuildingPlacement
{
    /// <summary>Retains claims made by opening and scouting earlier in the current decision.</summary>
    public Func<Guid, bool>? IsReserved { get; set; }

    private const int MaximumClearanceTicks = 600;
    private readonly BuildingSiteClearance _clearance = new();
    private readonly Dictionary<int, PendingSite> _pending = [];
    private readonly Dictionary<int, FixedVector2?> _positions = [];
    private int _decisionTick = -1;

    /// <summary>Gets units that gathering must leave to the clearance orders of this decision.</summary>
    public IReadOnlySet<Guid> ClearingUnitIds => _clearance.ClearingUnitIds;

    /// <summary>Gets the number of construction sites still waiting for own units to leave.</summary>
    public int PendingSiteCount => _pending.Count;

    /// <summary>Starts a decision without retaining live game access.</summary>
    public void BeginDecision(int tick)
    {
        if (_decisionTick == tick)
        {
            return;
        }

        _decisionTick = tick;
        _positions.Clear();
        _clearance.BeginDecision(tick);
    }

    /// <summary>Reserves retained construction sites and blocked tanker routes before scouting issues orders.</summary>
    public void ClearBeforeScouting(AiWorldView world, AiCommandIssuer commands)
    {
        BeginDecision(world.CurrentTick);
        var excluded = opening.UnitsClearingHeadquartersSite.ToHashSet();
        foreach (var pair in _pending.OrderBy(pair => pair.Key))
        {
            if (world.CurrentTick - pair.Value.StartedTick >= MaximumClearanceTicks) continue;
            _clearance.Clear(world, commands, BuildingSiteChecker.GetBounds(pair.Key, pair.Value.Anchor),
                excluded);
        }
        ClearBlockedOilRoute(world, commands, beforeScouting: true);
    }

    /// <inheritdoc/>
    public FixedVector2? FindPosition(AiWorldView world, int definitionId, Guid producerId)
    {
        BeginDecision(world.CurrentTick);
        if (_positions.TryGetValue(definitionId, out FixedVector2? cached))
        {
            return cached;
        }

        bool allowOwnUnits = true;
        if (_pending.TryGetValue(definitionId, out PendingSite? pending))
        {
            FixedVector2 retained = CampSiteFinder.GetPosition(definitionId, pending.Anchor);
            if (world.CurrentTick - pending.StartedTick < MaximumClearanceTicks &&
                world.Spatial.EvaluateBuildingPlacementAfterMovingOwnUnits(definitionId, retained) ==
                AiBuildingPlacementStatus.CanPlace)
            {
                _positions[definitionId] = retained;
                return retained;
            }

            allowOwnUnits = false;
            _pending.Remove(definitionId);
        }

        // Old requests may be withdrawn or displaced by the network's next decision.
        foreach (int id in _pending.Where(pair => world.CurrentTick - pair.Value.StartedTick >= MaximumClearanceTicks)
            .Select(pair => pair.Key).ToArray())
        {
            _pending.Remove(id);
        }

        CampLayoutBuilding[] reserved = [.. _pending.Select(pair => new CampLayoutBuilding(pair.Key, pair.Value.Anchor))];
        var shortlist = opening.Placement is null ? null : CampSiteFinder.Shortlist(world,
            CampBuildingSet.Resolve(world.Faction), opening.Site, opening.Regions, reserved, definitionId, allowOwnUnits);
        Point? anchor = shortlist is not null ? (shortlist.Count == 0 ? null : opening.Placement!.Building(world, shortlist, definitionId)) : CampSiteFinder.Find(world, CampBuildingSet.Resolve(world.Faction), opening.Site,
            opening.Regions, [], reserved, definitionId, allowOwnUnits)?.Anchor;
        FixedVector2? position = anchor is { } found ? CampSiteFinder.GetPosition(definitionId, found) : null;
        _positions[definitionId] = position;
        return position;
    }

    /// <inheritdoc/>
    public bool Prepare(AiWorldView world, AiCommandIssuer commands, int definitionId, FixedVector2 position)
    {
        BeginDecision(world.CurrentTick);
        Point anchor = AiGeometry.GetTile(position);
        if (world.Spatial.EvaluateBuildingPlacement(definitionId, position) == AiBuildingPlacementStatus.CanPlace)
        {
            _pending.Remove(definitionId);
            world.Decisions.Record(nameof(EconomyManager), "SelectBuildingSite", "shared camp placement",
                values: new Dictionary<string, object?> { ["definitionId"] = definitionId, ["anchor"] = anchor });
            return true;
        }

        if (!_pending.TryGetValue(definitionId, out PendingSite? pending) || pending.Anchor != anchor)
        {
            _pending[definitionId] = new(anchor, world.CurrentTick);
        }

        _clearance.Clear(world, commands, BuildingSiteChecker.GetBounds(definitionId, anchor),
            world.OwnUnitObservations.Where(unit => IsReserved?.Invoke(unit.Id) == true).Select(unit => unit.Id).ToHashSet());
        _clearance.PruneOrders();
        world.Decisions.Record(nameof(EconomyManager), "ClearBuildingSite", "own units block the selected building site",
            values: new Dictionary<string, object?> { ["definitionId"] = definitionId, ["anchor"] = anchor });
        return false;
    }

    /// <summary>Clears idle own blockers around one stalled automatic tanker without replacing its route.</summary>
    public void ClearBlockedOilRoute(AiWorldView world, AiCommandIssuer commands, bool beforeScouting = false)
    {
        var tanker = world.OwnUnitObservations.Where(unit => unit.BlockedMovementTicks >= 200 &&
            (unit.IsOilTanker || unit.PendingActionKind is not null))
            .OrderByDescending(unit => unit.IsOilTanker).ThenByDescending(unit => unit.BlockedMovementTicks).ThenBy(unit => unit.Id).FirstOrDefault();
        if (tanker is not null) ClearVehicleBlockers(world, commands, tanker.Id, margin: 2, beforeScouting);
    }

    /// <inheritdoc/>
    public void ClearDeploymentBlockers(AiWorldView world, AiCommandIssuer commands, Guid vehicleId) =>
        ClearVehicleBlockers(world, commands, vehicleId, margin: 1);

    /// <summary>Reserves nearby idle blockers for bounded clearance while the economic vehicle keeps its order.</summary>
    private void ClearVehicleBlockers(AiWorldView world, AiCommandIssuer commands, Guid vehicleId, int margin, bool beforeScouting = false)
    {
        BeginDecision(world.CurrentTick);
        var vehicle = world.OwnUnitObservations.FirstOrDefault(unit => unit.Id == vehicleId);
        if (vehicle is null)
        {
            return;
        }
        var bounds = AiGeometry.GetFootprintBounds(AiGeometry.GetCell(vehicle.Position),
            GameCoreLib.Production.UnitDefinitionCatalog.Get(vehicle.DefinitionId).NavigationSizeInTiles);
        bounds.Inflate(margin, margin);
        var excluded = world.OwnUnitObservations.Where(unit => (beforeScouting ? opening.UnitsClearingHeadquartersSite.Contains(unit.Id) : IsReserved?.Invoke(unit.Id) == true) || unit.Id == vehicleId || unit.PendingActionKind is not null ||
            AiDeployableVehicles.IsMobileHeadquarters(unit.DefinitionId) || AiDeployableVehicles.IsMobileOilExtractor(unit.DefinitionId))
            .Select(unit => unit.Id).ToHashSet();
        _clearance.Clear(world, commands, bounds, excluded, allowBlockedStartEscape: margin == 2);
        _clearance.PruneOrders();
        world.Decisions.Record(nameof(EconomyManager), "ClearDeploymentBlockers", "idle owned units block an economic vehicle route",
            vehicleId, values: new Dictionary<string, object?> { ["clearingUnits"] = _clearance.ClearingUnitIds.Count });
    }

    /// <summary>Retains a selected anchor while its clearance orders take effect.</summary>
    private sealed record PendingSite(Point Anchor, int StartedTick);
}
