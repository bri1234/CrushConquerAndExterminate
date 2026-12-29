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

using GameAi.AiBotArgon.Managers.CampDefense;
using GameAi.AiBotArgon.Managers.Combat;
using GameAi.AiBotArgon.Managers.Opening;
using GameAi.AiBotArgon.Managers.Production;
using GameAi.AiBotArgon.Managers.Units;
using GameAi.BuildingPlacement.Common;
using GameCoreLib;
using GameCoreLib.Actions;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Enums;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.Maintenance;

/// <summary>
/// Owns the technicians and sends them to repair damaged buildings.
/// </summary>
/// <remarks>
/// <para>
/// Repair competes with construction for both money and attention, and technicians are units of their own
/// rather than builders that happen to be idle. Separating the concern keeps the base manager about layout
/// and the repair budget about damage.
/// </para>
/// <para>
/// A technician enters the building it repairs and is used up; the building then regains up to 2500 hit points
/// within about eight seconds, at no further cost. A technician is therefore sent only where it pays: to a building
/// below <see cref="DamagedHealthPercent"/> of its hit points whose missing hit points are worth more than the
/// technician, measured by the building's price, that no technician repairs or approaches already, and that has no
/// armed enemy within <see cref="SafetyRadiusInTiles"/>, which would destroy the technician or the building anyway.
/// Extractors and power stations come first, then towers, then factories, then the other buildings; within each the
/// most damaged one. One technician leaves per decision. A technician within that distance of an armed enemy
/// withdraws to a reserve post of the camp out of its reach. After the opening, the manager orders technicians again
/// while fewer than <see cref="KeptTechnicians"/> are left. Helium's <c>RepairDispatcher</c> is the template.
/// </para>
/// <para>
/// A technician without a building to repair takes a technology bunker (<see cref="EnterBunker"/>): it is used up, and
/// the bunker releases one strong unit for the army, once per match.
/// </para>
/// </remarks>
public sealed class MaintenanceManager : GameManager, IUnitOrderOwner, IUnitOwner, IProductionOrderClient
{
    /// <summary>The health below which a building is repaired, in percent.</summary>
    private const int DamagedHealthPercent = 70;

    /// <summary>The distance within which an armed enemy keeps technicians away from a building.</summary>
    /// <remarks>An enemy whose weapons reach farther keeps them away by its reach and <see cref="ReachMarginInTiles"/>.</remarks>
    private const int SafetyRadiusInTiles = 10;

    /// <summary>The tiles beyond an enemy's weapon range that technicians keep away from it.</summary>
    private const int ReachMarginInTiles = 2;

    /// <summary>The technicians kept after the opening.</summary>
    internal const int KeptTechnicians = 2;

    /// <summary>The distance from the headquarters within which a technician takes a technology bunker.</summary>
    internal const int BunkerRadiusInTiles = 30;

    /// <summary>The distance within which an armed enemy keeps technicians away from a bunker.</summary>
    private const int BunkerSafetyRadiusInTiles = 15;

    /// <summary>The path cost within which a technician has to reach a bunker: about 70 tiles of way.</summary>
    private const int BunkerPathCostLimit = 1000;

    /// <summary>How often a technician is sent to the same bunker at most.</summary>
    /// <remarks>
    /// The game cancels an entry whose technician is blocked for 1.5 s, and the technician is idle again. On MLTI_06
    /// one technician was sent to the same bunker 104 times against Helium.
    /// </remarks>
    private const int MaximumBunkerAttempts = 3;

    /// <summary>How long an accepted replacement may show no running order before it is given up: thirty seconds.</summary>
    private const int ReplacementTimeoutTicks = 30 * GameRules.TicksPerSecond;

    private readonly UnitOrderBook _unitOrders = new();
    private CampBuildingSet? _camp;

    /// <summary>The order for replacement technicians, or null.</summary>
    private UnitOrder? _replacement;

    /// <summary>The replacement's request until the game accepts it, or null.</summary>
    private ProductionRequest? _replacementRequest;

    /// <summary>The tick since which the accepted replacement shows no running order, or null.</summary>
    private int? _replacementStallTick;

    /// <summary>The bunkers no technician reaches on the ground, which are not tried again.</summary>
    private readonly HashSet<Guid> _unreachableBunkers = [];

    /// <summary>How often a technician was sent to each bunker.</summary>
    private readonly Dictionary<Guid, int> _bunkerAttempts = [];

    /// <summary>Gets the identifiers of technicians reserved for maintenance.</summary>
    internal IReadOnlySet<Guid> AssignedUnitIds => _unitOrders.AssignedUnitIds;

    /// <inheritdoc/>
    IReadOnlySet<Guid> IUnitOwner.AssignedUnitIds => AssignedUnitIds;

    /// <inheritdoc/>
    UnitOrder IUnitOrderOwner.OrderUnits(int definitionId, int count) =>
        _unitOrders.OrderUnits(definitionId, count);

    /// <inheritdoc/>
    void IUnitOrderOwner.CancelOrder(UnitOrder order) => _unitOrders.Cancel(order);

    /// <summary>Claims the technicians of a resumed match, which no manager owns yet.</summary>
    /// <param name="context">The match preparation.</param>
    protected override void OnPrepare(PreparationContext context)
    {
        if (context.CurrentTick == 0)
        {
            return;
        }

        int technician = CampBuildingSet.Resolve(context.World.Faction).TechnicianDefinitionId;
        _unitOrders.AssignExistingUnits(context.World.OwnUnitObservations
            .Where(unit => unit.DefinitionId == technician)
            .Select(unit => unit.Id));
    }

    /// <inheritdoc/>
    protected override void OnDecide(DecisionContext context)
    {
        // An order claims its units only once it has seen its production start.
        _replacement?.IsStarted(context.World);
        _unitOrders.Update(context.World, unitId => context.IsOwnedByAnother(this, unitId));
        CampBuildingSet camp = _camp ??= CampBuildingSet.Resolve(context.World.Faction);
        AiMobileObservation[] technicians = [.. context.World.OwnUnitObservations
            .Where(unit => AssignedUnitIds.Contains(unit.Id) && unit.ContainerEntityId is null)
            .OrderBy(unit => unit.Id)];
        (Point Tile, int Radius)[] dangers = Dangers(context.World);
        HashSet<Guid> withdrawn = Withdraw(context, technicians, dangers);
        Dispatch(context, camp, [.. technicians.Where(unit => !withdrawn.Contains(unit.Id))], dangers);
        if (context.Manager<OpeningManager>().IsCompleted)
        {
            KeepTechnicians(context, camp, technicians.Length);
        }
    }

    /// <summary>Sends one idle technician to the most urgent damaged building.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="camp">The faction's camp buildings.</param>
    /// <param name="technicians">The living technicians outside of buildings.</param>
    /// <param name="dangers">The armed enemies and the distance within which they keep technicians away.</param>
    private void Dispatch(DecisionContext context, CampBuildingSet camp, IReadOnlyList<AiMobileObservation> technicians,
        IReadOnlyList<(Point Tile, int Radius)> dangers)
    {
        AiMobileObservation? idle = technicians.FirstOrDefault(unit =>
            unit.PendingActionKind is null && !unit.IsLeavingProducer);
        if (idle is null || context.Commands.RemainingBudget == 0)
        {
            return;
        }

        HashSet<Guid> approached = [.. technicians
            .Where(unit => unit.PendingActionKind == UnitActionKind.RepairBuilding && unit.TargetEntityId is not null)
            .Select(unit => unit.TargetEntityId!.Value)];
        AiStructureObservation? target = context.World.OwnStructureObservations
            .Where(structure => NeedsRepair(camp, structure) && !approached.Contains(structure.Id) &&
                !IsNearDanger(structure, dangers))
            .OrderBy(structure => Priority(camp, structure))
            .ThenBy(structure => (long)structure.HitPoints * 100 / structure.MaximumHitPoints)
            .ThenBy(structure => structure.Id)
            .FirstOrDefault();
        if (target is null)
        {
            EnterBunker(context, idle, technicians);
            return;
        }

        if (!context.Commands.RepairBuilding(idle.Id, target.Id).Accepted)
        {
            return;
        }

        Record(context.World, "RepairBuilding",
            "a damaged building is worth more than a technician and no armed enemy stands near it", idle.Id,
            target.Id, new Dictionary<string, object?>
            {
                ["definitionId"] = target.DefinitionId,
                ["healthPercent"] = (long)target.HitPoints * 100 / target.MaximumHitPoints,
                ["missingValue"] = MissingValue(camp, target),
            });
    }

    /// <summary>Sends an idle technician into the nearest unopened technology bunker near the camp.</summary>
    /// <remarks>
    /// The bunker lies within <see cref="BunkerRadiusInTiles"/> of the headquarters, as for Helium's
    /// <c>BunkerCommander</c>, the technician reaches it on the ground, and no armed enemy stands within
    /// <see cref="BunkerSafetyRadiusInTiles"/> of it. Only one technician heads for a bunker at a time, never while the
    /// camp is threatened or during the opening, and another technician stays for repairs, and a bunker gets at most
    /// <see cref="MaximumBunkerAttempts"/> technicians. Helium sends an escort along;
    /// Argon relies on the distance from the enemy instead.
    /// </remarks>
    /// <param name="context">The current decision.</param>
    /// <param name="idle">The idle technician.</param>
    /// <param name="technicians">The living technicians outside of buildings.</param>
    private void EnterBunker(DecisionContext context, AiMobileObservation idle,
        IReadOnlyList<AiMobileObservation> technicians)
    {
        AiWorldView world = context.World;
        if (technicians.Count < KeptTechnicians || !context.Manager<OpeningManager>().IsCompleted ||
            context.Manager<CampDefenseManager>().IsThreatened ||
            context.Manager<OpeningManager>().Site is not { } site)
        {
            return;
        }

        AiTechBunkerObservation[] bunkers = [.. world.CreateMapSnapshot().TechBunkers];
        if (technicians.Any(unit => unit.PendingActionKind == UnitActionKind.RepairBuilding &&
                bunkers.Any(bunker => bunker.Id == unit.TargetEntityId)))
        {
            return;
        }

        Point home = site.HeadquartersAnchor;
        (Point Tile, int Radius)[] dangers = Dangers(world);
        AiTechBunkerObservation? chosen = bunkers
            .Select(bunker => (Bunker: bunker, Tile: AiGeometry.GetTile(bunker.Position)))
            .Where(candidate => !candidate.Bunker.IsOpened && !_unreachableBunkers.Contains(candidate.Bunker.Id) &&
                _bunkerAttempts.GetValueOrDefault(candidate.Bunker.Id) < MaximumBunkerAttempts &&
                Distance(candidate.Tile, home) <= BunkerRadiusInTiles &&
                dangers.All(danger => Distance(danger.Tile, candidate.Tile) > BunkerSafetyRadiusInTiles))
            .OrderBy(candidate => Distance(candidate.Tile, home))
            .ThenBy(candidate => candidate.Bunker.Id)
            .Select(candidate => candidate.Bunker)
            .FirstOrDefault();
        if (chosen is null)
        {
            return;
        }

        AiPathCostMap reach = world.CreateSpatialQueries(ignoreFogOfWar: true)
            .FindPathCosts(idle.DefinitionId, AiGeometry.GetCell(idle.Position), BunkerPathCostLimit);
        if (CombatRoute.FindReachable(reach, world.MapView, AiGeometry.GetTile(chosen.Position)) is null)
        {
            _unreachableBunkers.Add(chosen.Id);
            return;
        }

        if (context.Commands.EnterTechBunker(idle.Id, chosen.Id).Accepted)
        {
            _bunkerAttempts[chosen.Id] = _bunkerAttempts.GetValueOrDefault(chosen.Id) + 1;
            Record(world, "EnterBunker", "no building needs a technician and a technology bunker lies near the camp",
                idle.Id, chosen.Id, new Dictionary<string, object?>
                {
                    ["tile"] = AiGeometry.GetTile(chosen.Position),
                    ["distance"] = Distance(AiGeometry.GetTile(chosen.Position), home),
                });
        }
    }

    /// <summary>Gets the Chebyshev distance between two tiles.</summary>
    private static int Distance(Point first, Point second) =>
        Math.Max(Math.Abs(first.X - second.X), Math.Abs(first.Y - second.Y));

    /// <summary>Checks whether a building qualifies for a technician.</summary>
    /// <param name="camp">The faction's camp buildings.</param>
    /// <param name="structure">The own structure.</param>
    /// <returns>
    /// Whether it is an operational building or tower below <see cref="DamagedHealthPercent"/>, not under repair, whose
    /// missing hit points are worth more than a technician.
    /// </returns>
    private static bool NeedsRepair(CampBuildingSet camp, AiStructureObservation structure) =>
        structure.State == StructureState.Operational &&
        structure.HitPoints > 0 && structure.MaximumHitPoints > 0 &&
        (long)structure.HitPoints * 100 < (long)structure.MaximumHitPoints * DamagedHealthPercent &&
        structure.ActiveRepairOperationCount == 0 &&
        MissingValue(camp, structure) > ProductionDefinitionCatalog.Get(camp.TechnicianDefinitionId).Cost;

    /// <summary>Gets what the missing hit points of a building are worth, measured by its price.</summary>
    /// <param name="camp">The faction's camp buildings.</param>
    /// <param name="structure">The own structure.</param>
    /// <returns>The price times the missing share of hit points; an extractor counts with its vehicle's price.</returns>
    private static long MissingValue(CampBuildingSet camp, AiStructureObservation structure)
    {
        int price = structure.DefinitionId == camp.OilExtractorDefinitionId
            ? ProductionDefinitionCatalog.Get(camp.MobileOilExtractorDefinitionId).Cost
            : ProductionDefinitionCatalog.TryGet(structure.DefinitionId, out ProductionDefinition? product)
                ? product.Cost
                : 0;
        return (long)price * (structure.MaximumHitPoints - structure.HitPoints) / structure.MaximumHitPoints;
    }

    /// <summary>Ranks a building: extractors and power stations, then towers, then factories, then the others.</summary>
    private static int Priority(CampBuildingSet camp, AiStructureObservation structure) =>
        structure.DefinitionId == camp.OilExtractorDefinitionId || structure.DefinitionId == camp.PowerStationDefinitionId
            ? 0
            : BuildingDefinitionCatalog.TryGet(structure.DefinitionId, out BuildingDefinition? building) &&
              building.Family == BuildingFamily.Tower
                ? 1
                : structure.DefinitionId == camp.VehicleFactoryDefinitionId ||
                  structure.DefinitionId == camp.InfantryFactoryDefinitionId
                    ? 2
                    : 3;

    /// <summary>Gets the tiles of the visible armed enemy units and structures and how far they keep technicians away.</summary>
    /// <remarks>
    /// A bunker reward fires from eleven tiles, so <see cref="SafetyRadiusInTiles"/> alone let technicians repair and
    /// wait within its reach: on MLTI_02 against Helium a Guard Droid and a Mechanoid destroyed 31 Ashborn technicians.
    /// </remarks>
    private static (Point Tile, int Radius)[] Dangers(AiWorldView world) =>
    [
        .. world.VisibleEnemyUnitObservations
            .Where(unit => IsArmed(unit.DefinitionId, unit.PrototypeConfigurationWord))
            .Select(unit => (AiGeometry.GetTile(unit.Position),
                SafetyRadius(unit.DefinitionId, unit.PrototypeConfigurationWord))),
        .. world.VisibleEnemyStructureObservations
            .Where(structure => IsArmed(structure.DefinitionId, 0))
            .Select(structure => (AiGeometry.GetTile(structure.Position), SafetyRadius(structure.DefinitionId, 0))),
    ];

    /// <summary>Gets the distance within which an armed enemy keeps technicians away.</summary>
    private static int SafetyRadius(int definitionId, int prototypeConfigurationWord) =>
        CombatLoadoutResolver.TryResolve(definitionId, prototypeConfigurationWord, out CombatDefinition? combat)
            ? Math.Max(SafetyRadiusInTiles,
                combat.MaximumRangeInPixels / CombatDefinition.PixelsPerTile + ReachMarginInTiles)
            : SafetyRadiusInTiles;

    /// <summary>Moves technicians that stand within reach of an armed enemy to the nearest reserve post out of reach.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="technicians">The living technicians outside of buildings.</param>
    /// <param name="dangers">The armed enemies and the distance within which they keep technicians away.</param>
    /// <returns>The technicians that move away or already do, which take no repair in this decision.</returns>
    /// <remarks>
    /// A technician waits where it left its last building, and one on its way to a repair keeps driving when an enemy
    /// comes near. Both withdraw to the camp's posts, which keep buildings out of reach repaired as before.
    /// </remarks>
    private HashSet<Guid> Withdraw(DecisionContext context, IReadOnlyList<AiMobileObservation> technicians,
        IReadOnlyList<(Point Tile, int Radius)> dangers)
    {
        var withdrawn = new HashSet<Guid>();
        if (dangers.Count == 0)
        {
            return withdrawn;
        }

        // The reserve's posts around the headquarters come first; a post just out of reach is in reach after a step.
        DefensePosition[] posts = [.. context.Manager<CampDefenseManager>().AvailablePositions
            .Where(position => !IsInDanger(position.Anchor, dangers))];
        Point[] safePosts = [.. posts.Any(position => position.Kind == DefensePositionKind.Reserve)
            ? posts.Where(position => position.Kind == DefensePositionKind.Reserve).Select(position => position.Anchor)
            : posts.Select(position => position.Anchor)];
        foreach (AiMobileObservation technician in technicians)
        {
            Point tile = AiGeometry.GetCell(technician.Position);
            if (technician.IsLeavingProducer || !IsInDanger(tile, dangers) || safePosts.Length == 0)
            {
                continue;
            }

            withdrawn.Add(technician.Id);
            Point post = safePosts.MinBy(anchor => Distance(anchor, tile));
            if (technician.TargetEntityId is null && technician.Destination == AiGeometry.GetPosition(post) ||
                context.Commands.RemainingBudget == 0)
            {
                continue;
            }

            if (context.Commands.Move(technician.Id, AiGeometry.GetPosition(post)).Accepted)
            {
                Record(context.World, "WithdrawTechnician", "an armed enemy can reach the technician", technician.Id,
                    values: new Dictionary<string, object?> { ["tile"] = tile, ["post"] = post });
            }
        }

        return withdrawn;
    }

    /// <summary>Checks whether a tile lies within the distance an armed enemy keeps technicians away.</summary>
    private static bool IsInDanger(Point tile, IReadOnlyList<(Point Tile, int Radius)> dangers) =>
        dangers.Any(danger => Distance(danger.Tile, tile) <= danger.Radius);

    /// <summary>Checks whether an entity carries a usable weapon.</summary>
    private static bool IsArmed(int definitionId, int prototypeConfigurationWord) =>
        CombatLoadoutResolver.TryResolve(definitionId, prototypeConfigurationWord, out CombatDefinition? combat) &&
        combat.IsArmed && combat.HasUsableRange;

    /// <summary>Checks whether an armed enemy keeps technicians away from a building.</summary>
    private static bool IsNearDanger(AiStructureObservation structure, IReadOnlyList<(Point Tile, int Radius)> dangers) =>
        IsInDanger(AiGeometry.GetTile(structure.Position), dangers);

    /// <summary>Orders technicians again while fewer than <see cref="KeptTechnicians"/> are left.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="camp">The faction's camp buildings.</param>
    /// <param name="technicians">The living technicians.</param>
    private void KeepTechnicians(DecisionContext context, CampBuildingSet camp, int technicians)
    {
        AiWorldView world = context.World;
        ProductionManager production = context.Manager<ProductionManager>();
        if (_replacement is not null)
        {
            FollowReplacement(context, production);
            return;
        }

        int definitionId = camp.TechnicianDefinitionId;
        if (technicians >= KeptTechnicians || world.FindProducers(definitionId).Count == 0 ||
            world.OwnOrders.Any(order => order.Kind == ProductionOrderKind.Product && order.DefinitionId == definitionId))
        {
            return;
        }

        _replacement = _unitOrders.OrderUnits(definitionId, KeptTechnicians - technicians);
        _replacement.Activate(world);
        _replacementRequest = _replacement.CreateRequest();
        Record(world, "RequestTechnicians", $"fewer than {KeptTechnicians} technicians are left",
            _replacementRequest.Id, values: new Dictionary<string, object?>
            {
                ["technicians"] = technicians,
                ["quantity"] = _replacementRequest.Quantity,
            });
        production.Submit(_replacementRequest, this);
    }

    /// <summary>Keeps the replacement's request in production and gives up an order that makes no progress.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="production">The production manager.</param>
    private void FollowReplacement(DecisionContext context, ProductionManager production)
    {
        UnitOrder order = _replacement!;
        if (order.IsCompleted)
        {
            _unitOrders.Cancel(order);
            _replacement = null;
            _replacementStallTick = null;
            return;
        }

        if (_replacementRequest is not null)
        {
            production.Submit(_replacementRequest, this);
            return;
        }

        // The accepted order shows up a few ticks later and disappears when the last technician leaves the factory.
        bool isRunning = context.World.OwnOrders.Any(running =>
            running.Kind == ProductionOrderKind.Product && running.DefinitionId == order.DefinitionId);
        if (isRunning)
        {
            _replacementStallTick = null;
            return;
        }

        _replacementStallTick ??= context.CurrentTick;
        if (context.CurrentTick - _replacementStallTick >= ReplacementTimeoutTicks)
        {
            _unitOrders.Cancel(order);
            _replacement = null;
            _replacementStallTick = null;
        }
    }

    /// <inheritdoc/>
    void IProductionOrderClient.OnCommandResult(Guid requestId, AiCommandResult result)
    {
        if (result.Accepted && _replacementRequest?.Id == requestId)
        {
            _replacementRequest = null;
        }
    }

    /// <inheritdoc/>
    internal override void DescribeState(ICollection<AiStateEntry> entries)
    {
        entries.Add(State("Maintenance", new Dictionary<string, object?>
        {
            ["technicians"] = AssignedUnitIds.Count,
            ["replacementOrdered"] = _replacement is not null,
        }));
    }
}
