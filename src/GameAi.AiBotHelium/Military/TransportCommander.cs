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

using GameAi.AiBotHelium.Knowledge;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Entity;
using GameCoreLib.Production;

namespace GameAi.AiBotHelium.Military;

/// <summary>Coordinates transport aircraft and their passengers.</summary>
internal sealed class TransportCommander
{
    /// <summary>Delay between boarding attempts.</summary>
    public const int BoardingCooldownTicks = 8 * GameRules.TicksPerSecond;

    /// <summary>The tick from which the passengers may board again.</summary>
    private int _nextBoardingTick;

    /// <summary>Gets the running drop mission, or null.</summary>
    public TransportMission? Mission
    {
        get;
        private set;
    }

    /// <summary>Gets whether no reserve unit joins the passengers, because the last mission found no landing region.</summary>
    public bool IsCollectionPaused
    {
        get;
        private set;
    }

    /// <summary>Leads the transporters and the passengers for one decision.</summary>
    /// <param name="commands">The command issuer of the decision.</param>
    /// <param name="situation">The facts of the decision.</param>
    /// <param name="roster">The squads.</param>
    /// <param name="regions">The region graph of the map.</param>
    /// <param name="home">The threat at home of the decision.</param>
    public void Lead(AiCommandIssuer commands, Situation situation, SquadRoster roster, RegionGraph regions, HomeDefense home)
    {
        ArgumentNullException.ThrowIfNull(commands);
        ArgumentNullException.ThrowIfNull(situation);
        ArgumentNullException.ThrowIfNull(roster);
        ArgumentNullException.ThrowIfNull(regions);
        ArgumentNullException.ThrowIfNull(home);

        Dictionary<Guid, AiMobileObservation> units = situation.OwnUnits.ToDictionary(unit => unit.Id);
        if (Mission is not null && Mission.Advance(commands, units, roster))
        {
            Mission = null;
        }

        Squad transporters = roster.Transporters;
        Squad passengers = roster.Passengers;
        if (transporters.Count == 0)
        {
            if (passengers.Count > 0 && roster.IsHomeThreatened)
            {
                SquadOrders.Attack(passengers, commands, home.GatheringPointThreat.DamageSum, situation.CurrentTick);
            }

            return;
        }

        if (!IsCollectionPaused)
        {
            CollectFromReserve(roster, situation, home);
        }

        AiMobileObservation[] idle = transporters.Members
            .Where(id => Mission?.TransporterIds.Contains(id) != true && IsIdle(units[id]))
            .Select(id => units[id])
            .ToArray();
        bool isBusy = idle.Length < transporters.Count;
        bool isGatheringPointThreatened = home.GatheringPointThreat.DamageSum != 0;
        Guid[] loaded = idle.Where(transporter => CountPassengers(transporter.Id, units) > 0).Select(transporter => transporter.Id).ToArray();
        if ((isGatheringPointThreatened || roster.IsHomeThreatened) && loaded.Length > 0)
        {
            commands.UnloadTransportGroup(loaded);
        }

        if (passengers.Count == 0 || isGatheringPointThreatened || situation.CurrentTick < _nextBoardingTick)
        {
            return;
        }

        if (Board(commands, passengers, idle, units))
        {
            _nextBoardingTick = situation.CurrentTick + BoardingCooldownTicks;
            IsCollectionPaused = false;
            return;
        }

        if (isBusy || loaded.Length == 0)
        {
            return;
        }

        if (TransportMission.CreatePlan(situation, regions, home) is not TransportPlan plan)
        {
            IsCollectionPaused = true;
            return;
        }

        Guid[] cargo = units.Values.Where(unit => unit.ContainerEntityId is Guid container && loaded.Contains(container))
            .Select(unit => unit.Id)
            .ToArray();
        var mission = new TransportMission(plan, loaded, cargo);
        if (mission.Start(commands, roster.CreatePathId()))
        {
            Mission = mission;
        }
    }

    /// <summary>Assigns seats to passengers, each to the first transporter that still has room for it.</summary>
    /// <param name="passengers">The passengers outside in their order, with the places each takes.</param>
    /// <param name="transporters">The idle transporters in their order, with their free places.</param>
    /// <returns>The passengers each transporter takes; transporters that take nobody are left out.</returns>
    public static Dictionary<Guid, List<Guid>> AssignSeats(IReadOnlyList<(Guid Id, int Cost)> passengers,
        IReadOnlyList<(Guid Id, int Free)> transporters)
    {
        ArgumentNullException.ThrowIfNull(passengers);
        ArgumentNullException.ThrowIfNull(transporters);

        int[] free = [.. transporters.Select(transporter => transporter.Free)];
        var seats = new Dictionary<Guid, List<Guid>>();
        foreach ((Guid passengerId, int cost) in passengers)
        {
            for (int index = 0; index < transporters.Count; index++)
            {
                if (free[index] >= cost)
                {
                    free[index] -= cost;
                    Guid transporterId = transporters[index].Id;
                    if (!seats.TryGetValue(transporterId, out List<Guid>? taken))
                    {
                        taken = [];
                        seats[transporterId] = taken;
                    }

                    taken.Add(passengerId);
                    break;
                }
            }
        }

        return seats;
    }

    /// <summary>Gets whether a transporter is parked without any order.</summary>
    /// <param name="transporter">The own transporter.</param>
    /// <returns>Whether it may take passengers or start a mission.</returns>
    private static bool IsIdle(AiMobileObservation transporter) =>
        (transporter.FlightState is null or AircraftFlightState.Parked) &&
        transporter.Destination == transporter.Position &&
        transporter.RoutePathId == 0 &&
        transporter.PendingActionKind is null &&
        !transporter.IsUnloadRequested &&
        !transporter.IsLeavingProducer;

    /// <summary>Counts the units inside a transporter.</summary>
    /// <param name="transporterId">The transporter.</param>
    /// <param name="units">Helium's units of the decision by identifier.</param>
    /// <returns>The number of passengers on board.</returns>
    private static int CountPassengers(Guid transporterId, Dictionary<Guid, AiMobileObservation> units) =>
        units.Values.Count(unit => unit.ContainerEntityId == transporterId);

    /// <summary>Moves the first reserve unit that cannot reach the enemy buildings to the passengers.</summary>
    /// <param name="roster">The squads.</param>
    /// <param name="situation">The facts of the decision.</param>
    /// <param name="home">The threat at home of the decision.</param>
    private static void CollectFromReserve(SquadRoster roster, Situation situation, HomeDefense home)
    {
        if (!situation.HasEnemyBuildings)
        {
            return;
        }

        foreach (Guid unitId in roster.Reserve.Members)
        {
            if ((roster.Members[unitId].MovementMask & home.EnemyReachMask) == 0)
            {
                roster.Reserve.Remove(unitId);
                roster.Passengers.Add(unitId);
                return;
            }
        }
    }

    /// <summary>Lets the passengers outside board the idle transporters with room for them.</summary>
    /// <param name="commands">The command issuer of the decision.</param>
    /// <param name="passengers">The passengers.</param>
    /// <param name="idle">The idle transporters.</param>
    /// <param name="units">Helium's units of the decision by identifier.</param>
    /// <returns>Whether a boarding command went out.</returns>
    private static bool Board(AiCommandIssuer commands, Squad passengers, AiMobileObservation[] idle,
        Dictionary<Guid, AiMobileObservation> units)
    {
        (Guid Id, int Cost)[] outside = passengers.Members
            .Where(id => units[id].ContainerEntityId is null)
            .Select(id => (id, UnitDefinitionCatalog.Get(units[id].DefinitionId).TransportCost))
            .ToArray();
        (Guid Id, int Free)[] room = idle
            .Select(transporter => (transporter.Id, GetFreeCapacity(transporter, units)))
            .ToArray();
        bool boarded = false;
        foreach ((Guid transporterId, List<Guid> seated) in AssignSeats(outside, room))
        {
            boarded |= commands.EnterTransportGroup(seated, transporterId).Accepted;
        }

        return boarded;
    }

    /// <summary>Gets the free places of a transporter.</summary>
    /// <param name="transporter">The own transporter.</param>
    /// <param name="units">Helium's units of the decision by identifier.</param>
    /// <returns>Its capacity less the places its passengers take.</returns>
    private static int GetFreeCapacity(AiMobileObservation transporter, Dictionary<Guid, AiMobileObservation> units)
    {
        int used = units.Values
            .Where(unit => unit.ContainerEntityId == transporter.Id)
            .Sum(unit => UnitDefinitionCatalog.Get(unit.DefinitionId).TransportCost);
        return UnitDefinitionCatalog.Get(transporter.DefinitionId).TransportCapacity - used;
    }
}
