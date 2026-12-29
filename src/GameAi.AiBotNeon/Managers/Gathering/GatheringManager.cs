using GameAi.AiBotNeon.Placement;
using GameAi.BuildingPlacement.CampLayout;
using GameAi.EconomyModel.Game;
using GameAi.BuildOrder;
/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Enums;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameAi.BuildingPlacement.Common;

namespace GameAi.AiBotNeon.Managers.Gathering;

/// <summary>Parks idle ground combat units outside the camp so production exits and economic routes stay clear.</summary>
/// <param name="isReserved">Reports units already claimed by opening or construction clearance this decision.</param>
public sealed partial class GatheringManager(Func<Guid, bool>? isReserved = null, PlacementController? placement = null) : GameManager
{
    private int _headquarters;
    private int _infantryFactory;
    private readonly HashSet<Guid> _gathered = [];
    private readonly HashSet<Guid> _rallied = [];
    private int _nextRefreshTick;

    /// <inheritdoc/>
    protected override void OnPrepare(AiWorldView world)
    {
        var camp = CampBuildingSet.Resolve(world.Faction);
        _headquarters = camp.HeadquartersDefinitionId;
        _infantryFactory = camp.InfantryFactoryDefinitionId;
    }

    /// <inheritdoc/>
    protected override void OnDecide(AiWorldView world, AiCommandIssuer commands)
    {
        if (placement is not null && world.CurrentTick >= _nextRefreshTick)
        {
            _rallied.Clear();
            _gathered.Clear();
            _nextRefreshTick = world.CurrentTick + RallyLearning.ObservationTicks;
        }

        var home = world.OwnStructureObservations.FirstOrDefault(building => building.DefinitionId == _headquarters &&
            building.State == StructureState.Operational);
        if (home is null)
        {
            return;
        }

        // Keep the rally inside the map; economic vehicles retain their automatic transport orders.
        var destination = placement is null ? Parking(world, home.Position, 0) : (FixedVector2?)null;
        foreach (var producer in world.OwnStructureObservations.Where(building => building.State == StructureState.Operational &&
            !_rallied.Contains(building.Id) && building.DefinitionId == _infantryFactory))
        {
            if (placement is not null)
            {
                int infantry = GameEconomyDefinitions.Capture(world).Roles[BuildOrderRoles.InfantryType1];
                var start = ExistingCampBuildings.FindTrafficReach(world.Spatial, infantry, AiGeometry.GetTile(producer.Position)).Start;
                destination = placement.Rally(world, home.Position, infantry, AiGeometry.GetPosition(start));
            }
            if (destination is not null && commands.SetRallyPoint(producer.Id, destination.Value).Accepted)
            {
                _rallied.Add(producer.Id);
            }
        }
        foreach (var unit in world.OwnUnitObservations.Where(unit =>
            (unit.Kind is ProductionProductKind.Infantry or ProductionProductKind.Vehicle) &&
            !unit.IsOilTanker && !AiDeployableVehicles.IsMobileHeadquarters(unit.DefinitionId) &&
            !AiDeployableVehicles.IsMobileOilExtractor(unit.DefinitionId) && unit.PendingActionKind is null &&
            !unit.IsLeavingProducer && !_gathered.Contains(unit.Id) && placement?.Learning.IsTracking(unit.Id) != true &&
            isReserved?.Invoke(unit.Id) != true).Take(2))
        {
            var parking = placement is null ? Parking(world, home.Position, _gathered.Count)
                : placement.Rally(world, home.Position, unit.DefinitionId, unit.Position);
            if (parking is null) continue;
            if (GameAi.AiBotNeon.Combat.CombatCandidates.Distance(unit.Position, parking.Value) <= 3)
            {
                _gathered.Add(unit.Id);
                continue;
            }
            if (commands.Move(unit.Id, parking.Value).Accepted)
            {
                _gathered.Add(unit.Id);
                placement?.TrackRally(world, unit, parking.Value);
            }
        }
    }

    /// <summary>Spreads arriving combat units on a bounded grid beyond the economic building rows.</summary>
    private static FixedVector2 Parking(AiWorldView world, FixedVector2 home, int slot)
    {
        int x = Math.Clamp((int)(home.X.RawValue >> Fixed64.FractionalBits) + (slot % 8 * 2 - 8) * 32, 2 * 32, (world.MapView.WidthInTiles - 3) * 32);
        int y = Math.Clamp((int)(home.Y.RawValue >> Fixed64.FractionalBits) + (22 + slot / 8 % 8 * 2) * 32, 2 * 32, (world.MapView.HeightInTiles - 3) * 32);
        return FixedVector2.FromPixels(x, y);
    }
}
