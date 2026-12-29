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
using GameCoreLib.Ai.Support;
using GameCoreLib.Combat;
using GameCoreLib.Enums;
using GameCoreLib.Numerics;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotHelium.Military;

/// <summary>
/// Coordinates reserve deployment, aircraft, transport, combat and retreats.
/// </summary>
/// <param name="randomSeed">The seed that breaks ties in the region searches.</param>
internal sealed class MilitaryCommander(int randomSeed)
{
    /// <summary>The distance from the base center on both axes below which a squad counts as near home.</summary>
    public const int HomeRangeInTiles = 60;

    /// <summary>The multiple of the basic infantry's damage the reserve must exceed to attack.</summary>
    public const int AttackThresholdFactor = 20;

    /// <summary>The share of the reserve that attacks while enemies stand at the gathering point.</summary>
    public const int ThreatenedAttackPercent = 80;

    /// <summary>The balance at or below which a squad in combat retreats.</summary>
    public const int RetreatBalance = -50;

    /// <summary>The approach momentum within the last 4 s above which a retreating squad leaves a rear guard behind.</summary>
    public const int RearGuardMomentum = 6000;

    /// <summary>The number of members the air group needs at least to attack on its own.</summary>
    public const int AirGroupMinimumSize = 3;

    /// <summary>Delay before a retreating squad searches for another destination.</summary>
    public const int RetreatSearchTicks = 10 * GameRules.TicksPerSecond;

    private readonly Random _random = new(randomSeed);
    private readonly BunkerCommander _bunkers = new();

    /// <summary>Gets the transporters' leadership.</summary>
    public TransportCommander Transport
    {
        get;
    } = new();

    /// <summary>Gets the squads.</summary>
    public SquadRoster Roster
    {
        get;
    } = new();

    /// <summary>Runs the military part of one decision.</summary>
    /// <param name="commands">The command issuer of the decision.</param>
    /// <param name="situation">The facts of the decision.</param>
    /// <param name="roles">The role definitions of Helium's faction.</param>
    /// <param name="regions">The region graph of the map.</param>
    /// <param name="home">The threat at home of the decision.</param>
    /// <param name="damage">The hit memory, already updated for the decision.</param>
    /// <param name="isBaseHit">Whether an own building, an extractor or one of its tankers was hit recently.</param>
    /// <param name="hasRepairTarget">Whether repairs take priority over a new bunker mission.</param>
    public void Think(AiCommandIssuer commands, Situation situation, HeliumRoles roles, RegionGraph regions, HomeDefense home,
        DamageMemory damage, bool isBaseHit, bool hasRepairTarget = false)
    {
        ArgumentNullException.ThrowIfNull(commands);
        ArgumentNullException.ThrowIfNull(situation);
        ArgumentNullException.ThrowIfNull(roles);
        ArgumentNullException.ThrowIfNull(regions);
        ArgumentNullException.ThrowIfNull(home);
        ArgumentNullException.ThrowIfNull(damage);

        Roster.Update(situation, roles, regions, home, damage, isBaseHit);
        _bunkers.Dispatch(commands, situation, roles, regions, home, Roster, hasRepairTarget);
        var search = new RegionSearch(regions, regionId => situation.GetHostileProfile(regionId).DamageSum, _random);
        if (Roster.Reserve.Count > 0)
        {
            if (Roster.IsHomeThreatened)
            {
                Defend(commands, situation, home);
            }
            else
            {
                LaunchAttack(commands, situation, roles, regions, home, search);
            }
        }

        LeadAirGroup(commands, situation, home);
        Transport.Lead(commands, situation, Roster, regions, home);
        LeadActiveSquads(commands, situation, regions, home, search);
        LeadRetreatingSquads(commands, situation, search);
        _bunkers.Lead(commands, situation, Roster);
        foreach (Squad squad in Roster.ActiveSquads.Concat(Roster.RetreatingSquads))
        {
            SquadOrders.RouteNewMembers(squad, commands);
        }

        SetRallyPoints(commands, situation, roles, home);
    }

    /// <summary>Checks whether a squad is near home.</summary>
    /// <param name="squad">The measured squad.</param>
    /// <param name="home">The threat at home of the decision.</param>
    /// <returns>Whether the squad is near the base center in a region it can reach from home.</returns>
    public static bool IsNearHome(Squad squad, HomeDefense home)
    {
        ArgumentNullException.ThrowIfNull(squad);
        ArgumentNullException.ThrowIfNull(home);

        if (home.Base is not BaseRectangle rectangle)
        {
            return false;
        }

        Point center = rectangle.Center;
        return Math.Abs(center.X - squad.Center.X) < HomeRangeInTiles && Math.Abs(center.Y - squad.Center.Y) < HomeRangeInTiles &&
            (squad.AnyMovementMask & home.GetReachMask(squad.MainRegionId)) != 0;
    }

    /// <summary>Gets the damage the reserve must exceed to attack.</summary>
    /// <param name="roles">The role definitions of Helium's faction.</param>
    /// <returns>20 times the damage of the faction's basic infantry.</returns>
    public static int GetAttackThreshold(HeliumRoles roles)
    {
        ArgumentNullException.ThrowIfNull(roles);
        return AttackThresholdFactor * Effectiveness.ForDefinition(roles.BasicInfantryDefinitionId).Sum;
    }

    /// <summary>
    /// Gets the balance of a squad in combat: its forces and the friendly forces of its main region
    /// against the enemies within its radius.
    /// </summary>
    /// <param name="squad">The measured squad.</param>
    /// <param name="situation">The facts of the decision.</param>
    /// <returns>The balance from −100 to 100.</returns>
    public static int GetCombatBalance(Squad squad, Situation situation)
    {
        ArgumentNullException.ThrowIfNull(squad);
        ArgumentNullException.ThrowIfNull(situation);

        var forces = new CombatProfile();
        forces.Add(squad.Forces);
        forces.Add(situation.GetFriendlyProfile(squad.MainRegionId));
        return ForceComparison.Compare(forces, squad.EnemyForces, situation.EnemyWeightPercent);
    }

    /// <summary>Lets the whole reserve form a squad against the enemies at the gathering point, which attacks at once.</summary>
    /// <param name="commands">The command issuer of the decision.</param>
    /// <param name="situation">The facts of the decision.</param>
    /// <param name="home">The threat at home of the decision.</param>
    private void Defend(AiCommandIssuer commands, Situation situation, HomeDefense home)
    {
        if (Roster.FormFromReserve(home.GatheringPointThreat, RegionGraph.AllMovementMask, 100, situation.EnemyWeightPercent) is Squad squad)
        {
            SquadOrders.Attack(squad, commands, home.GatheringPointThreat.DamageSum, situation.CurrentTick);
        }
    }

    /// <summary>Sends part of the reserve to the nearest region with enemy buildings when it is strong enough.</summary>
    /// <param name="commands">The command issuer of the decision.</param>
    /// <param name="situation">The facts of the decision.</param>
    /// <param name="roles">The role definitions of Helium's faction.</param>
    /// <param name="regions">The region graph of the map.</param>
    /// <param name="home">The threat at home of the decision.</param>
    /// <param name="search">The region search of the decision.</param>
    private void LaunchAttack(AiCommandIssuer commands, Situation situation, HeliumRoles roles, RegionGraph regions,
        HomeDefense home, RegionSearch search)
    {
        Squad reserve = Roster.Reserve;
        int weight = situation.EnemyWeightPercent;
        int threshold = GetAttackThreshold(roles);
        if (!IsReadyToAttack(reserve.Forces, weight, threshold) ||
            (search.Find(reserve.MainRegionId, reserve.CommonMovementMask, situation.HasEnemyBuildingsIn) ??
             search.Find(reserve.MainRegionId, reserve.AnyMovementMask, situation.HasEnemyBuildingsIn)) is not RegionSearchResult target)
        {
            return;
        }

        int percent = home.GatheringPointThreat.DamageSum != 0 ? ThreatenedAttackPercent : 100;
        if (Roster.FormFromReserve(Roster.StrongestThreat, target.PathMask, percent, weight) is Squad squad &&
            (!IsReadyToAttack(squad.Forces, weight, threshold) || !AdvanceOrAttack(squad, commands, situation, regions, target.RegionId)))
        {
            Roster.ReturnToReserve(squad);
        }
    }

    /// <summary>Gets whether forces may attack: they outweigh the strongest threat and exceed the attack threshold.</summary>
    /// <param name="forces">The forces of the reserve or of the squad formed from it.</param>
    /// <param name="enemyWeightPercent">The share of the hostile damage that counts.</param>
    /// <param name="threshold">The damage the forces must exceed.</param>
    /// <returns>Whether the forces may attack.</returns>
    private bool IsReadyToAttack(CombatProfile forces, int enemyWeightPercent, int threshold) =>
        ForceComparison.Compare(forces, Roster.StrongestThreat, enemyWeightPercent) > 0 && forces.DamageSum > threshold;

    /// <summary>Lets the air group attack, fight on or fly home.</summary>
    /// <param name="commands">The command issuer of the decision.</param>
    /// <param name="situation">The facts of the decision.</param>
    /// <param name="home">The threat at home of the decision.</param>
    private void LeadAirGroup(AiCommandIssuer commands, Situation situation, HomeDefense home)
    {
        Squad airGroup = Roster.AirGroup;
        if (airGroup.Count == 0)
        {
            return;
        }

        bool isResting = airGroup.State == SquadState.Resting;
        int balance = isResting
            ? ForceComparison.Compare(airGroup.Forces, Roster.StrongestThreat, situation.EnemyWeightPercent)
            : ForceComparison.Compare(airGroup.Forces, airGroup.EnemyForces, ForceComparison.AirGroupEnemyWeightPercent);
        if (balance > 0 && airGroup.Count >= AirGroupMinimumSize || Roster.IsHomeThreatened)
        {
            SquadOrders.Attack(airGroup, commands, airGroup.EnemyForces.DamageSum, situation.CurrentTick);
        }
        else if (!isResting && home.GatheringPoint is Point gatheringPoint && SquadOrders.ReturnHome(airGroup, commands, gatheringPoint))
        {
            airGroup.State = SquadState.Resting;
        }
    }

    /// <summary>Lets every active squad attack, retreat, advance or go home into the reserve.</summary>
    /// <param name="commands">The command issuer of the decision.</param>
    /// <param name="situation">The facts of the decision.</param>
    /// <param name="regions">The region graph of the map.</param>
    /// <param name="home">The threat at home of the decision.</param>
    /// <param name="search">The region search of the decision.</param>
    private void LeadActiveSquads(AiCommandIssuer commands, Situation situation, RegionGraph regions, HomeDefense home,
        RegionSearch search)
    {
        int weight = situation.EnemyWeightPercent;
        int tick = situation.CurrentTick;
        bool isHomeOutweighed = ForceComparison.Compare(home.GatheringPointDefenders, home.GatheringPointThreat, weight) < 0;
        foreach (Squad squad in Roster.ActiveSquads.ToArray())
        {
            bool isNearHome = IsNearHome(squad, home);
            if (isHomeOutweighed && isNearHome)
            {
                SquadOrders.Attack(squad, commands, squad.EnemyForces.DamageSum, tick);
                continue;
            }

            if (squad.EnemyForces.DamageSum != 0 || squad.WasRecentlyHit)
            {
                Fight(squad, commands, situation, search);
                continue;
            }

            if (squad.State == SquadState.RearGuard)
            {
                squad.State = SquadState.Ready;
            }

            if (squad.State is not (SquadState.Ready or SquadState.Attacking))
            {
                continue;
            }

            if (!isNearHome)
            {
                bool acts = search.Find(squad.MainRegionId, squad.CommonMovementMask, situation.HasEnemyBuildingsIn) is RegionSearchResult target &&
                    AdvanceOrAttack(squad, commands, situation, regions, target.RegionId);
                if (!acts && !SquadOrders.Attack(squad, commands, squad.EnemyForces.DamageSum, tick))
                {
                    squad.State = SquadState.Ready;
                }
            }
            else if (OutweighsStrongestThreat(squad, weight))
            {
                SquadOrders.Attack(squad, commands, squad.EnemyForces.DamageSum, tick);
            }
            else if (home.GatheringPoint is Point gatheringPoint && SquadOrders.ReturnHome(squad, commands, gatheringPoint))
            {
                Roster.ReturnToReserve(squad);
            }
        }
    }

    /// <summary>Lets a squad in combat retreat, leaving a rear guard behind, or attack.</summary>
    /// <param name="squad">The squad in combat.</param>
    /// <param name="commands">The command issuer of the decision.</param>
    /// <param name="situation">The facts of the decision.</param>
    /// <param name="search">The region search of the decision.</param>
    private void Fight(Squad squad, AiCommandIssuer commands, Situation situation, RegionSearch search)
    {
        int tick = situation.CurrentTick;
        bool mayRetreat = squad.State != SquadState.RearGuard &&
            situation.GetFriendlyProfile(squad.MainRegionId).GetHitPoints(DamageClass.Building) == 0;
        if (!mayRetreat || GetCombatBalance(squad, situation) > RetreatBalance ||
            !TryRetreat(squad, commands, situation, search, squad.EnemyForces.DamageSum))
        {
            SquadOrders.Attack(squad, commands, squad.EnemyForces.DamageSum, tick);
            return;
        }

        Roster.Retreat(squad);
        if (squad.RecentApproachMomentum > RearGuardMomentum && Roster.FormRearGuard(squad, situation.EnemyWeightPercent) is Squad rearGuard)
        {
            SquadOrders.Attack(rearGuard, commands, rearGuard.EnemyForces.DamageSum, tick);
            rearGuard.State = SquadState.RearGuard;
        }
    }

    /// <summary>Refreshes follow destinations and searches retreat targets every 10 s even while squads are moving.</summary>
    /// <param name="commands">The command issuer of the decision.</param>
    /// <param name="situation">The facts of the decision.</param>
    /// <param name="search">The region search of the decision.</param>
    private void LeadRetreatingSquads(AiCommandIssuer commands, Situation situation, RegionSearch search)
    {
        foreach (Squad squad in Roster.RetreatingSquads.ToArray())
        {
            if (squad.FollowTargetId is Guid previous &&
                (!Roster.Members.ContainsKey(previous) || squad.Members.Contains(previous)))
            {
                squad.FollowTargetId = null;
                squad.NextRetreatSearchTick = situation.CurrentTick;
            }

            if (situation.CurrentTick >= squad.NextRetreatSearchTick)
            {
                squad.NextRetreatSearchTick = situation.CurrentTick + RetreatSearchTicks;
                TryRetreat(squad, commands, situation, search, squad.ThreatValue);
            }

            if (squad.FollowTargetId is Guid targetId && Roster.Members.TryGetValue(targetId, out SquadMember target))
            {
                SquadOrders.FollowUnit(squad, commands, targetId, AiGeometry.GetTile(target.Position));
            }
        }
    }

    /// <summary>Sends a squad toward the nearest reserve or friendly squad.</summary>
    /// <param name="squad">The squad.</param>
    /// <param name="commands">The command issuer of the decision.</param>
    /// <param name="situation">The facts of the decision.</param>
    /// <param name="search">The region search of the decision.</param>
    /// <param name="threatValue">The threat value the squad keeps for merges.</param>
    /// <returns>Whether the squad retreats.</returns>
    private bool TryRetreat(Squad squad, AiCommandIssuer commands, Situation situation, RegionSearch search, int threatValue)
    {
        if (search.Find(squad.MainRegionId, squad.CommonMovementMask, regionId => GetRetreatTarget(squad, regionId) is not null)
                is not RegionSearchResult found ||
            GetRetreatTarget(squad, found.RegionId) is not Squad target)
        {
            return false;
        }

        bool accepted = target.Count == 0
            ? SquadOrders.RetreatToPoint(squad, commands, target.Center, Roster.CreatePathId())
            : SquadOrders.FollowUnit(squad, commands, target.Members[0],
                AiGeometry.GetTile(Roster.Members[target.Members[0]].Position));
        if (!accepted)
        {
            return false;
        }

        squad.ThreatValue = threatValue;
        squad.NextRetreatSearchTick = situation.CurrentTick + RetreatSearchTicks;
        return true;
    }

    /// <summary>Gets the squad a retreating squad may retreat to in one region.</summary>
    /// <param name="squad">The retreating squad.</param>
    /// <param name="regionId">The region.</param>
    /// <returns>The reserve, when the region is the reserve's, or another squad that claimed the region; else null.</returns>
    private Squad? GetRetreatTarget(Squad squad, int regionId)
    {
        if (regionId == Roster.Reserve.MainRegionId)
        {
            return Roster.Reserve;
        }

        return Roster.RegionHolders.TryGetValue(regionId, out Squad? holder) && holder != squad && holder.Count > 0 ? holder : null;
    }

    /// <summary>
    /// Sends a squad to the center of a region with enemy buildings, or lets it attack when it
    /// already stands in that region.
    /// </summary>
    /// <param name="squad">The squad.</param>
    /// <param name="commands">The command issuer of the decision.</param>
    /// <param name="situation">The facts of the decision.</param>
    /// <param name="regions">The region graph of the map.</param>
    /// <param name="regionId">The region with enemy buildings.</param>
    /// <returns>Whether the squad advances or attacks.</returns>
    private bool AdvanceOrAttack(Squad squad, AiCommandIssuer commands, Situation situation, RegionGraph regions, int regionId) =>
        regionId == squad.MainRegionId
            ? SquadOrders.Attack(squad, commands, squad.EnemyForces.DamageSum, situation.CurrentTick)
            : SquadOrders.FollowRoute(squad, commands, regions.GetRegion(regionId).CenterTile, Roster.CreatePathId(), SquadState.Advancing);

    /// <summary>Gets whether the reserve and a squad together outweigh the strongest threat.</summary>
    /// <param name="squad">The measured squad.</param>
    /// <param name="enemyWeightPercent">The share of the hostile damage that counts.</param>
    /// <returns>Whether the balance is positive.</returns>
    private bool OutweighsStrongestThreat(Squad squad, int enemyWeightPercent)
    {
        var forces = new CombatProfile();
        forces.Add(Roster.Reserve.Forces);
        forces.Add(squad.Forces);
        return ForceComparison.Compare(forces, Roster.StrongestThreat, enemyWeightPercent) > 0;
    }

    /// <summary>Sets the rally point of each operational factory to the gathering point.</summary>
    /// <param name="commands">The command issuer of the decision.</param>
    /// <param name="situation">The facts of the decision.</param>
    /// <param name="roles">The role definitions of Helium's faction.</param>
    /// <param name="home">The threat at home of the decision.</param>
    private static void SetRallyPoints(AiCommandIssuer commands, Situation situation, HeliumRoles roles, HomeDefense home)
    {
        if (home.GatheringPoint is not Point gatheringPoint)
        {
            return;
        }

        FixedVector2 rallyPoint = AiGeometry.GetPosition(gatheringPoint);
        foreach (AiStructureObservation factory in situation.OwnStructures)
        {
            bool isFactory = factory.DefinitionId == roles.Camp.VehicleFactoryDefinitionId ||
                factory.DefinitionId == roles.Camp.InfantryFactoryDefinitionId;
            if (isFactory && factory.State == StructureState.Operational && factory.RallyPoint != rallyPoint &&
                commands.RemainingBudget > 0)
            {
                commands.SetRallyPoint(factory.Id, rallyPoint);
            }
        }
    }
}
