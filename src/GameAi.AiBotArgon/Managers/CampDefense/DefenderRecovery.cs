/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Production;

namespace GameAi.AiBotArgon.Managers.CampDefense;

/// <summary>Keeps damaged defenders off the frontline until they have recovered and sends vehicles to repair.</summary>
/// <remarks>
/// A defender leaves the frontline below one health threshold and may only return above a higher
/// one. The gap prevents a unit from shuttling between the reserve and an approach while its
/// health stays in between. Only a ground vehicle recovers, because a repair bay repairs it. Infantry never heals there:
/// recovery would park it for the rest of the match, and a veteran regenerates on its post as well as in the reserve,
/// as long as it stands still, so infantry fights on at any health.
/// <para>
/// A vehicle that gives up its way to the repair bay, for example because it is stuck, is sent again only after
/// <see cref="RepairOrderRetryTicks"/>; a vehicle that is blocked right now is not sent at all, because the game
/// would cancel the order at once. Sending such a vehicle in every decision spent the command budget for nothing.
/// At most <see cref="VisitorsPerRepairBay"/> vehicles head for a bay at once, one inside and one waiting; the others
/// wait in the reserve. After a battle, eight vehicles sent at once blocked each other's way, gave up and were sent
/// again up to 34 times. A vehicle that has not docked <see cref="VisitorTimeoutTicks"/> after its order no longer
/// counts: two vehicles fighting their way back from the army held both places for minutes, while vehicles next to
/// the bay waited.
/// </para>
/// </remarks>
internal sealed class DefenderRecovery
{
    private const int MinimumFrontlineHealthPercent = 40;
    private const int ReturnHealthPercent = 80;

    /// <summary>How long a vehicle is not sent to a repair bay again: ten seconds.</summary>
    private const int RepairOrderRetryTicks = 10 * GameRules.TicksPerSecond;

    /// <summary>The vehicles that may head for one repair bay at the same time.</summary>
    private const int VisitorsPerRepairBay = 2;

    /// <summary>How long a vehicle on its way to a repair bay counts as its visitor: one minute.</summary>
    private const int VisitorTimeoutTicks = 60 * GameRules.TicksPerSecond;

    private readonly HashSet<Guid> _recovering = [];

    /// <summary>The tick of the last repair bay order, by vehicle.</summary>
    private readonly Dictionary<Guid, int> _repairOrderTicks = [];

    /// <summary>The recovering defenders as last observed, for diagnostics.</summary>
    private AiMobileObservation[] _observed = [];

    /// <summary>Gets the recovering defenders as observed in the last update.</summary>
    internal IReadOnlyList<AiMobileObservation> Observed => _observed;

    /// <summary>Gets the defenders that are currently recovering.</summary>
    internal IReadOnlySet<Guid> RecoveringUnitIds => _recovering;

    /// <summary>Gets whether a defender is recovering.</summary>
    /// <param name="unitId">The defender's identifier.</param>
    /// <returns>True when the defender must stay off the frontline.</returns>
    internal bool IsRecovering(Guid unitId) => _recovering.Contains(unitId);

    /// <summary>Gets whether a defender may take or keep a frontline assignment.</summary>
    /// <param name="unit">The defender.</param>
    /// <returns>True when the defender is not recovering and either healthy or unable to heal.</returns>
    internal bool IsFitForFrontline(AiMobileObservation unit) =>
        !_recovering.Contains(unit.Id) && (HealthPercent(unit) >= MinimumFrontlineHealthPercent || !CanHeal(unit));

    /// <summary>Marks a defender as recovering after it retreated from an overwhelmed approach, if it can heal.</summary>
    /// <param name="world">The world view of the decision, which carries the decision log.</param>
    /// <param name="unit">The defender.</param>
    internal void BeginRecovery(AiWorldView world, AiMobileObservation unit)
    {
        if (CanHeal(unit) && _recovering.Add(unit.Id))
        {
            RecordStart(world, unit);
        }
    }

    /// <summary>Updates recovery from the current health of every defender.</summary>
    /// <param name="world">The world view of the decision, which carries the decision log.</param>
    /// <param name="defenders">All living defenders, including units inside a repair bay.</param>
    internal void Update(AiWorldView world, IReadOnlyList<AiMobileObservation> defenders)
    {
        foreach (Guid gone in _recovering.Where(id => defenders.All(unit => unit.Id != id)).Order().ToArray())
        {
            _recovering.Remove(gone);
            RecordEnd(world, gone, "the unit was lost or handed over", null);
        }

        foreach (AiMobileObservation unit in defenders)
        {
            int health = HealthPercent(unit);
            if (health < MinimumFrontlineHealthPercent && CanHeal(unit) && _recovering.Add(unit.Id))
            {
                RecordStart(world, unit);
            }
            else if (health >= ReturnHealthPercent && _recovering.Remove(unit.Id))
            {
                RecordEnd(world, unit.Id, "the unit healed", health);
            }
        }

        _observed = [.. defenders.Where(unit => _recovering.Contains(unit.Id)).OrderBy(unit => unit.Id)];
    }

    /// <summary>Checks whether a unit can heal in a repair bay: a ground vehicle.</summary>
    /// <param name="unit">The unit.</param>
    /// <returns>Whether recovery can bring the unit back to health.</returns>
    internal static bool CanHeal(AiMobileObservation unit) =>
        unit.Kind == ProductionProductKind.Vehicle && !unit.IsAirborne;

    /// <summary>Explains that a defender began to recover.</summary>
    private static void RecordStart(AiWorldView world, AiMobileObservation unit) =>
        world.Decisions.Record(nameof(CampDefenseManager), "RecoveryStarted",
            "the defender is too weak for the frontline and can heal", unit.Id,
            values: new Dictionary<string, object?>
            {
                ["definitionId"] = unit.DefinitionId,
                ["healthPercent"] = HealthPercent(unit),
            });

    /// <summary>Explains that a defender's recovery ended.</summary>
    private static void RecordEnd(AiWorldView world, Guid unitId, string reason, int? healthPercent) =>
        world.Decisions.Record(nameof(CampDefenseManager), "RecoveryEnded", reason, unitId,
            values: new Dictionary<string, object?> { ["healthPercent"] = healthPercent });

    /// <summary>Sends one recovering vehicle per decision to the nearest operational repair bay with room.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="units">The defenders available for orders.</param>
    /// <param name="commanded">Units that already received an order in this decision; extended by this call.</param>
    internal void IssueRepairOrder(DecisionContext context, IReadOnlyList<AiMobileObservation> units,
        HashSet<Guid> commanded)
    {
        if (context.Commands.RemainingBudget == 0)
        {
            return;
        }

        AiStructureObservation[] repairBays = [.. context.World.OwnStructureObservations
            .Where(structure => structure.State == StructureState.Operational &&
                BuildingDefinitionCatalog.TryGet(structure.DefinitionId, out BuildingDefinition? definition) &&
                definition.IsRepairBay &&
                context.World.OwnUnitObservations.Count(unit => unit.RepairBayEntityId == structure.Id &&
                    IsVisiting(unit, context.CurrentTick)) < VisitorsPerRepairBay)];
        if (repairBays.Length == 0)
        {
            return;
        }

        foreach (Guid gone in _repairOrderTicks.Keys.Where(id => !_recovering.Contains(id)).ToArray())
        {
            _repairOrderTicks.Remove(gone);
        }

        foreach (AiMobileObservation unit in units)
        {
            if (!_recovering.Contains(unit.Id) || commanded.Contains(unit.Id) ||
                unit.Kind != ProductionProductKind.Vehicle || unit.IsAirborne ||
                unit.RepairBayState != RepairBayState.None || unit.HitPoints >= unit.MaximumHitPoints ||
                unit.BlockedMovementTicks > 0 ||
                context.CurrentTick - _repairOrderTicks.GetValueOrDefault(unit.Id, int.MinValue / 2) <
                RepairOrderRetryTicks)
            {
                continue;
            }

            AiStructureObservation repairBay = repairBays
                .OrderBy(bay => Distance(unit, bay))
                .First();
            AiCommandResult result = context.Commands.RepairVehicle(unit.Id, repairBay.Id);
            context.World.Decisions.Record(nameof(CampDefenseManager), "RepairVehicle",
                result.Accepted ? "a recovering vehicle drives to the nearest repair bay" : result.Status.ToString(),
                unit.Id, repairBay.Id, new Dictionary<string, object?> { ["healthPercent"] = HealthPercent(unit) });
            if (result.Accepted)
            {
                _repairOrderTicks[unit.Id] = context.CurrentTick;
                commanded.Add(unit.Id);
                return;
            }
        }
    }

    /// <summary>Checks whether a vehicle occupies a place of its repair bay.</summary>
    /// <param name="unit">The vehicle.</param>
    /// <param name="tick">The current tick.</param>
    /// <returns>
    /// Whether it is inside, backing in, or on its way or waiting for less than <see cref="VisitorTimeoutTicks"/>.
    /// </returns>
    private bool IsVisiting(AiMobileObservation unit, int tick) =>
        unit.RepairBayState is RepairBayState.BackingIntoRepairBay or RepairBayState.Repairing ||
        unit.RepairBayState is RepairBayState.TravellingToRepairBay or RepairBayState.WaitingForRepairBay &&
        tick - _repairOrderTicks.GetValueOrDefault(unit.Id, tick) < VisitorTimeoutTicks;

    /// <summary>Gets a unit's remaining health as an integer percentage.</summary>
    /// <param name="unit">The unit.</param>
    /// <returns>The health percentage, or zero for a unit without hit points.</returns>
    internal static int HealthPercent(AiMobileObservation unit) =>
        unit.MaximumHitPoints > 0
            ? (int)((long)unit.HitPoints * 100 / unit.MaximumHitPoints) : 0;

    /// <summary>Gets the Chebyshev distance in tiles between a unit and a structure.</summary>
    private static int Distance(AiMobileObservation unit, AiStructureObservation structure)
    {
        var first = AiGeometry.GetCell(unit.Position);
        var second = AiGeometry.GetTile(structure.Position);
        return Math.Max(Math.Abs(first.X - second.X), Math.Abs(first.Y - second.Y));
    }
}
