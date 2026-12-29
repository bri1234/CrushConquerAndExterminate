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
using GameCoreLib.Ai;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotHelium.Military;

/// <summary>Tracks squad membership, reserves and retreats across decisions.</summary>
internal sealed class SquadRoster
{
    /// <summary>The share of a retreating squad that stays behind as its rear guard.</summary>
    public const int RearGuardPercent = 50;

    /// <summary>Arrival tolerance on each axis for gathering points outside the base.</summary>
    public const int HomecomingDistanceInTiles = 2;

    private readonly List<Squad> _activeSquads = [];
    private readonly List<Squad> _retreatingSquads = [];
    private readonly List<Squad> _escortSquads = [];

    /// <summary>The values of every own unit of the latest decision.</summary>
    private Dictionary<Guid, SquadMember> _members = [];

    /// <summary>The upkeep of the latest decision, or null before the first one.</summary>
    private SquadTargeting? _targeting;

    /// <summary>The squad that claimed each region in the merges of the latest decision.</summary>
    private Dictionary<int, Squad> _regionHolders = [];

    /// <summary>The identifier of the latest route.</summary>
    private uint _lastPathId;

    /// <summary>Gets the reserve, the pool of all new combat units.</summary>
    public Squad Reserve
    {
        get;
    } = new(keepsWhenEmpty: true);

    /// <summary>Gets the units waiting for or riding in a transporter.</summary>
    public Squad Passengers
    {
        get;
    } = new(keepsWhenEmpty: true);

    /// <summary>Gets the air group.</summary>
    public Squad AirGroup
    {
        get;
    } = new(keepsWhenEmpty: true, isAirGroup: true);

    /// <summary>Gets the transporters.</summary>
    public Squad Transporters
    {
        get;
    } = new(keepsWhenEmpty: true, isAirGroup: true);

    /// <summary>Gets the active squads.</summary>
    public IReadOnlyList<Squad> ActiveSquads => _activeSquads;

    /// <summary>Gets the retreating squads.</summary>
    public IReadOnlyList<Squad> RetreatingSquads => _retreatingSquads;

    /// <summary>Gets the squads protecting bunker technicians.</summary>
    public IReadOnlyList<Squad> EscortSquads => _escortSquads;

    /// <summary>Gets the values of every own unit of the latest decision.</summary>
    public IReadOnlyDictionary<Guid, SquadMember> Members => _members;

    /// <summary>Gets the squad that claimed each region during merging.</summary>
    public IReadOnlyDictionary<int, Squad> RegionHolders => _regionHolders;

    /// <summary>
    /// Gets whether the base, its tanker routes or the reserve recently came under attack.
    /// </summary>
    public bool IsHomeThreatened
    {
        get;
        private set;
    }

    /// <summary>Gets the strongest threat of the latest decision.</summary>
    public CombatProfile StrongestThreat => _targeting?.StrongestThreat ?? new CombatProfile();

    /// <summary>Updates the squads for one decision.</summary>
    /// <param name="situation">The facts of the decision.</param>
    /// <param name="roles">The role definitions of Helium's faction.</param>
    /// <param name="regions">The region graph of the map.</param>
    /// <param name="home">The threat at home of the decision.</param>
    /// <param name="damage">The hit memory, already updated for the decision.</param>
    /// <param name="isBaseHit">Whether an own building, an extractor or one of its tankers was hit recently.</param>
    public void Update(Situation situation, HeliumRoles roles, RegionGraph regions, HomeDefense home, DamageMemory damage,
        bool isBaseHit)
    {
        ArgumentNullException.ThrowIfNull(situation);
        ArgumentNullException.ThrowIfNull(roles);
        ArgumentNullException.ThrowIfNull(regions);
        ArgumentNullException.ThrowIfNull(home);
        ArgumentNullException.ThrowIfNull(damage);

        _members = situation.OwnUnits.ToDictionary(unit => unit.Id, SquadMember.From);
        foreach (Squad squad in GetAllSquads())
        {
            squad.RemoveDead(_members.ContainsKey);
        }

        _activeSquads.RemoveAll(squad => squad.Count == 0);
        _retreatingSquads.RemoveAll(squad => squad.Count == 0);
        _escortSquads.RemoveAll(squad => squad.Count == 0);
        AssignNewUnits(situation, roles, home);

        _targeting = new SquadTargeting(situation, regions, home, damage);
        Squad[] groundSquads = [Reserve, Passengers, .. _activeSquads, .. _retreatingSquads, .. _escortSquads];
        foreach (Squad squad in groundSquads)
        {
            _targeting.Measure(squad, _members);
        }

        _targeting.Measure(AirGroup, _members);
        if (Reserve.Count == 0 && home.GatheringPoint is Point gatheringPoint)
        {
            Reserve.Center = gatheringPoint;
            Reserve.MainRegionId = regions.GetRegionId(gatheringPoint);
        }

        _regionHolders = Merge(_activeSquads, _retreatingSquads, Reserve,
            squad => home.Base?.Contains(squad.Center) == true ||
                squad.MainRegionId == Reserve.MainRegionId &&
                Math.Abs(squad.Center.X - Reserve.Center.X) <= HomecomingDistanceInTiles &&
                Math.Abs(squad.Center.Y - Reserve.Center.Y) <= HomecomingDistanceInTiles);

        groundSquads = [Reserve, Passengers, .. _activeSquads, .. _retreatingSquads, .. _escortSquads];
        foreach (Squad squad in groundSquads)
        {
            // Keep the gathering point of an empty reserve; populated squads may have gained members.
            if (squad.Count > 0)
            {
                _targeting.Measure(squad, _members);
            }
        }

        IsHomeThreatened = isBaseHit || Reserve.WasRecentlyHit;
        foreach (Squad squad in groundSquads)
        {
            _targeting.ChooseTarget(squad, IsHomeThreatened);
            squad.RememberApproachMomentum(situation.CurrentTick);
        }

        _targeting.ChooseAirTarget(AirGroup);
    }

    /// <summary>
    /// Forms an active squad from the reserve and gives it its upkeep at once, so that it can act in
    /// the decision it forms in.
    /// </summary>
    /// <param name="enemyForces">The enemy profile the squad is formed against.</param>
    /// <param name="movementMask">The movement bits a member must share.</param>
    /// <param name="percent">The share of the reserve to take, or 0 for the balance mode.</param>
    /// <param name="enemyWeightPercent">The share of the hostile damage that counts in the balance mode.</param>
    /// <returns>The new squad, or null when no member fits.</returns>
    public Squad? FormFromReserve(CombatProfile enemyForces, int movementMask, int percent, int enemyWeightPercent) =>
        FormFrom(Reserve, enemyForces, movementMask, percent, enemyWeightPercent);

    /// <summary>Forms an active squad of chosen members of another squad and gives it its upkeep at once.</summary>
    /// <param name="source">The squad the members leave, such as the passengers after a drop.</param>
    /// <param name="unitIds">The members that form the new squad.</param>
    /// <returns>The new squad, or null when none of the units belongs to the source.</returns>
    public Squad? FormSquad(Squad source, IEnumerable<Guid> unitIds)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(unitIds);

        var squad = new Squad(keepsWhenEmpty: false);
        foreach (Guid unitId in unitIds)
        {
            if (source.Remove(unitId))
            {
                squad.Add(unitId);
            }
        }

        if (squad.Count == 0 || _targeting is null)
        {
            return null;
        }

        _targeting.Measure(source, _members);
        _targeting.Measure(squad, _members);
        _targeting.ChooseTarget(squad, IsHomeThreatened);
        _activeSquads.Add(squad);
        return squad;
    }

    /// <summary>Forms a bunker escort in balance mode and separates it from the normal attack groups.</summary>
    public Squad? FormEscort(CombatProfile enemies, int movementMask, int enemyWeightPercent, Guid technicianId)
    {
        Squad? squad = FormFromReserve(enemies, movementMask, percent: 0, enemyWeightPercent);
        if (squad is not null)
        {
            _activeSquads.Remove(squad);
            _escortSquads.Add(squad);
            squad.ProtectedTargetId = technicianId;
            squad.State = SquadState.Escorting;
        }

        return squad;
    }

    /// <summary>Creates the identifier of a new route.</summary>
    /// <returns>A non-zero identifier.</returns>
    public uint CreatePathId()
    {
        _lastPathId = _lastPathId == uint.MaxValue ? 1 : _lastPathId + 1;
        return _lastPathId;
    }

    /// <summary>
    /// Splits half of a retreating squad off as its rear guard, which fights on against the squad's
    /// enemies.
    /// </summary>
    /// <param name="squad">The retreating squad.</param>
    /// <param name="enemyWeightPercent">The share of the hostile damage that counts.</param>
    /// <returns>The rear guard as a new active squad, or null when no member fits.</returns>
    public Squad? FormRearGuard(Squad squad, int enemyWeightPercent)
    {
        ArgumentNullException.ThrowIfNull(squad);
        return FormFrom(squad, squad.EnemyForces, RegionGraph.AllMovementMask, RearGuardPercent, enemyWeightPercent);
    }

    /// <summary>Moves an active squad into the retreating squads.</summary>
    /// <param name="squad">The active squad.</param>
    public void Retreat(Squad squad)
    {
        ArgumentNullException.ThrowIfNull(squad);

        if (_activeSquads.Remove(squad))
        {
            _retreatingSquads.Add(squad);
        }
    }

    /// <summary>Returns an active or retreating squad to the reserve.</summary>
    /// <remarks>Refreshes the reserve immediately because further squads may use its forces in this decision.</remarks>
    /// <param name="squad">The squad.</param>
    public void ReturnToReserve(Squad squad)
    {
        ArgumentNullException.ThrowIfNull(squad);

        squad.MoveMembersTo(Reserve);
        _activeSquads.Remove(squad);
        _retreatingSquads.Remove(squad);
        _escortSquads.Remove(squad);

        if (_targeting is not null)
        {
            _targeting.Measure(Reserve, _members);
            IsHomeThreatened |= Reserve.WasRecentlyHit;
            _targeting.ChooseTarget(Reserve, IsHomeThreatened);
        }
    }

    /// <summary>Merges squads in the same main region and returns retreating squads at home to the reserve.</summary>
    /// <param name="activeSquads">The active squads in list order; merged squads leave the list.</param>
    /// <param name="retreatingSquads">The retreating squads in list order; merged squads leave the list.</param>
    /// <param name="reserve">The reserve.</param>
    /// <param name="isHome">Returns whether a retreating squad has come home.</param>
    /// <returns>The squad that claimed each region.</returns>
    public static Dictionary<int, Squad> Merge(List<Squad> activeSquads, List<Squad> retreatingSquads, Squad reserve,
        Func<Squad, bool> isHome)
    {
        ArgumentNullException.ThrowIfNull(activeSquads);
        ArgumentNullException.ThrowIfNull(retreatingSquads);
        ArgumentNullException.ThrowIfNull(reserve);
        ArgumentNullException.ThrowIfNull(isHome);

        var holders = new Dictionary<int, Squad>();
        foreach (Squad squad in activeSquads.ToArray())
        {
            if (CanMerge(squad))
            {
                MergeInRegion(holders, squad, activeSquads, activeSquads, retreatingSquads);
            }
        }

        foreach (Squad squad in retreatingSquads.ToArray())
        {
            if (!CanMerge(squad))
            {
                continue;
            }

            if (!holders.ContainsKey(squad.MainRegionId) && isHome(squad))
            {
                squad.MoveMembersTo(reserve);
                retreatingSquads.Remove(squad);
            }
            else
            {
                MergeInRegion(holders, squad, retreatingSquads, activeSquads, retreatingSquads);
            }
        }

        return holders;
    }

    /// <summary>Checks whether a squad's current state permits merging.</summary>
    /// <param name="squad">The squad.</param>
    /// <returns>Whether the squad may merge.</returns>
    private static bool CanMerge(Squad squad) =>
        squad.MainRegionId != 0 &&
        squad.State is SquadState.Ready or SquadState.Advancing or SquadState.Attacking or SquadState.Retreating;

    /// <summary>Lets a squad claim its main region, or merges it with the squad that claimed it.</summary>
    /// <param name="holders">The squad that claimed each region so far.</param>
    /// <param name="squad">The squad.</param>
    /// <param name="list">The list the squad belongs to.</param>
    /// <param name="activeSquads">The active squads.</param>
    /// <param name="retreatingSquads">The retreating squads.</param>
    private static void MergeInRegion(Dictionary<int, Squad> holders, Squad squad, List<Squad> list, List<Squad> activeSquads,
        List<Squad> retreatingSquads)
    {
        if (!holders.TryGetValue(squad.MainRegionId, out Squad? holder))
        {
            holders[squad.MainRegionId] = squad;
        }
        else if (holder.ThreatValue < squad.ThreatValue)
        {
            squad.MoveMembersTo(holder);
            list.Remove(squad);
        }
        else
        {
            holder.MoveMembersTo(squad);
            activeSquads.Remove(holder);
            retreatingSquads.Remove(holder);
            holders[squad.MainRegionId] = squad;
        }
    }

    /// <summary>Forms a new active squad from the members of another squad and gives it its upkeep at once.</summary>
    /// <param name="source">The squad the members come from.</param>
    /// <param name="enemyForces">The enemy profile the squad is formed against.</param>
    /// <param name="movementMask">The movement bits a member must share.</param>
    /// <param name="percent">The share of the source to take, or 0 for the balance mode.</param>
    /// <param name="enemyWeightPercent">The share of the hostile damage that counts in the balance mode.</param>
    /// <returns>The new squad, or null when no member fits.</returns>
    private Squad? FormFrom(Squad source, CombatProfile enemyForces, int movementMask, int percent, int enemyWeightPercent)
    {
        if (_targeting is null ||
            SquadFormation.Form(source, enemyForces, movementMask, percent, enemyWeightPercent, _members) is not Squad squad)
        {
            return null;
        }

        _targeting.Measure(source, _members);
        _targeting.Measure(squad, _members);
        _targeting.ChooseTarget(squad, IsHomeThreatened);
        _activeSquads.Add(squad);
        return squad;
    }

    /// <summary>Lists every squad.</summary>
    /// <returns>The fixed, the active and the retreating squads.</returns>
    private IEnumerable<Squad> GetAllSquads() => [Reserve, Passengers, AirGroup, Transporters, .. _activeSquads, .. _retreatingSquads, .. _escortSquads];

    /// <summary>Determines whether a unit without a ground route should wait for transport.</summary>
    /// <param name="movementMask">The movement bits of the unit.</param>
    /// <param name="situation">The facts of the decision.</param>
    /// <param name="roles">The role definitions of Helium's faction.</param>
    /// <param name="home">The threat at home of the decision.</param>
    /// <returns>
    /// Whether transporters exist, enemy buildings are known, no enemy damage stands at the
    /// gathering point and the unit's movement bits reach no enemy building from home.
    /// </returns>
    public static bool NeedsTransport(int movementMask, Situation situation, HeliumRoles roles, HomeDefense home)
    {
        ArgumentNullException.ThrowIfNull(situation);
        ArgumentNullException.ThrowIfNull(roles);
        ArgumentNullException.ThrowIfNull(home);

        return situation.CountOwn(roles.TransporterDefinitionId) > 0 && situation.HasEnemyBuildings &&
            home.GatheringPointThreat.DamageSum == 0 && (movementMask & home.EnemyReachMask) == 0;
    }

    /// <summary>Assigns ungrouped units to squads.</summary>
    /// <param name="situation">The facts of the decision.</param>
    /// <param name="roles">The role definitions of Helium's faction.</param>
    /// <param name="home">The threat at home of the decision.</param>
    private void AssignNewUnits(Situation situation, HeliumRoles roles, HomeDefense home)
    {
        var assigned = GetAllSquads().SelectMany(squad => squad.Members).ToHashSet();
        foreach (AiMobileObservation unit in situation.OwnUnits.OrderBy(unit => unit.Id))
        {
            if (assigned.Contains(unit.Id))
            {
                continue;
            }

            if (unit.DefinitionId == roles.TransporterDefinitionId)
            {
                Transporters.Add(unit.Id);
            }
            else if (!DefinitionTraits.IsArmed(unit))
            {
                continue;
            }
            else if (DefinitionTraits.IsAircraft(unit.DefinitionId))
            {
                AirGroup.Add(unit.Id);
            }
            else if (NeedsTransport(_members[unit.Id].MovementMask, situation, roles, home))
            {
                Passengers.Add(unit.Id);
            }
            else
            {
                Reserve.Add(unit.Id);
            }
        }
    }
}
