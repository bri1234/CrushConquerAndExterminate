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

using GameAi.AiBotArgon.Managers.Combat;
using GameAi.AiBotArgon.Managers.Units;
using GameAi.AiBotArgon.Perception;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.Strategy;

/// <summary>Finds the places the army may attack and decides when it attacks which of them.</summary>
/// <remarks>
/// <list type="bullet">
/// <item><description><b>Places:</b> every remembered enemy structure that the army can reach on the ground is a
/// candidate, together with everything the squad clears around it. A place that only amphibious units reach counts
/// only while no place can be reached on the ground; the combat manager then sends those across the water, and a
/// remote island would otherwise turn the whole army amphibious. An occupied enemy start without a known
/// structure is a candidate as well, as long as an enemy unit is known there at a current position: a starting
/// force that has not deployed yet has no structure.</description></item>
/// <item><description><b>Choice:</b> the candidate with the lowest estimated defense per value, then the nearest.
/// Outlying extractors and power stations therefore come before the main camp, unless the main camp is weaker.
/// The defense counts the armed structures the squad has to clear and the armed units remembered within
/// <see cref="DefenseRadiusInTiles"/>, which can join the fight within seconds. Army and defenders are compared with
/// <see cref="CombatForce"/>, each rated against the other, as a squad does when it decides to retreat, and the defense
/// is expressed on the scale of the army's strength (<see cref="Rate"/>).</description></item>
/// <item><description><b>Trigger:</b> the army attacks with at least <see cref="MinimumUnits"/> units, or the
/// configuration's larger number, when its strength reaches the superiority of the configuration times the defense. It
/// also attacks when the enemy's estimated army fell by <see cref="CounterAttackDropPercent"/> % within
/// <see cref="CounterAttackWindowTicks"/> and the army at least matches the defense, and once it has
/// <see cref="FullArmyUnits"/> units or more than <see cref="IdleResourcesLimit"/> resources stay unused, it attacks
/// the weakest candidate it beats with the superiority. Except for the counter-attack, the army also needs
/// <see cref="EnemyArmyFactor"/> times the strength of the enemy's known ground army, which can meet it on the way
/// wherever the target lies. An army at <see cref="ArmyLimitUnits"/> attacks the weakest candidate it beats with the
/// superiority also without that factor.</description></item>
/// <item><description><b>Forecast:</b> the strategy passes the sortie forecast (<see cref="SortieForecast"/>).
/// Superiority and factor then only admit a candidate: the army attacks the first admitted candidate in the order of
/// the choice whose forecast trade pays, and a full army does not attack a candidate the forecast rejects, so that
/// sorties just above the superiority against towers out of the army's reach are left out.</description></item>
/// <item><description><b>Several enemies:</b> the enemy army, its fall and the factor refer to the owner of the
/// candidate. Every enemy defends only itself, so with three enemies the army needs twice the army of the one it
/// attacks, not of all three, and an enemy's units that fight a third player do not count
/// (<see cref="DefendingArmies"/>). Each rule tries the nearest enemy first and chooses among its candidates as
/// above. With one enemy every rule is the same as without owners.</description></item>
/// <item><description><b>Lost camp:</b> a player without a structure and without a mobile headquarters can neither
/// produce nor rebuild, so its army attacks the weakest candidate of the nearest enemy at once, without the superiority
/// and the factor. In matches of four players, such remnants kept up to 150 units at the place of their lost camp until
/// the end, and the match stayed undecided.</description></item>
/// </list>
/// </remarks>
internal sealed class AttackDecision
{
    /// <summary>The fewest units that attack.</summary>
    internal const int MinimumUnits = 6;

    /// <summary>The radius around a candidate within which remembered enemy units count toward its defense.</summary>
    internal const int DefenseRadiusInTiles = 40;

    /// <summary>The fall of the enemy's army, in percent, that opens a counter-attack.</summary>
    internal const int CounterAttackDropPercent = 40;

    /// <summary>The time within which the enemy's army has to fall for a counter-attack: one minute.</summary>
    internal const int CounterAttackWindowTicks = 60 * GameRules.TicksPerSecond;

    /// <summary>The army size from which the army attacks the weakest candidate without waiting.</summary>
    internal const int FullArmyUnits = 30;

    /// <summary>The army size at which the army stops growing and attacks without the enemy army factor.</summary>
    /// <remarks>
    /// Three times <see cref="FullArmyUnits"/>. In self-play armies of up to 560 units jammed, with more than 100 of
    /// them blocked at the end of 37 of 90 runs. At twice <see cref="FullArmyUnits"/>, the money piled up against
    /// Helium (24642 after 60 min on MLTI_12) and camps that had held with 200 units fell.
    /// </remarks>
    internal const int ArmyLimitUnits = 3 * FullArmyUnits;

    /// <summary>The unused resources from which the army attacks the weakest candidate without waiting.</summary>
    internal const int IdleResourcesLimit = 3000;

    /// <summary>How many times the strength of the enemy's known ground army the army needs to attack.</summary>
    /// <remarks>
    /// The defense of a candidate counts only the enemies near it, and the enemy's army met the squads on their way.
    /// Against Helium, sorties that met an enemy below twice their strength lost about three times the value they
    /// destroyed (the strength measure rates every unit against vehicles and knows no armor, rank or range), and the
    /// sorties with a bad trade had departed with a median of 1.4 to 2.0 times the enemy's known army, the others with
    /// 4.5 times.
    /// </remarks>
    internal const double EnemyArmyFactor = 2.0;

    /// <summary>How long a candidate the combat manager found no path to is left out: two minutes.</summary>
    internal const int UnreachableRestTicks = 2 * 60 * GameRules.TicksPerSecond;

    /// <summary>How often the reachable tiles are measured again: once a minute.</summary>
    private const int ReachRefreshTicks = 60 * GameRules.TicksPerSecond;

    /// <summary>How long a place whose route passes too many towers is not chosen again: thirty seconds.</summary>
    internal const int DefendedRouteRestTicks = 30 * GameRules.TicksPerSecond;

    /// <summary>The fewest reachable tiles that say something about the map, more than any pocket between buildings.</summary>
    internal const int MinimumReachTiles = 100;

    /// <summary>How many units are tried per measurement of the reachable tiles.</summary>
    private const int MaximumPathfinders = 8;

    /// <summary>The value of a structure that cannot be produced, such as a deployed headquarters.</summary>
    private const int UnpricedStructureValue = 1000;

    /// <summary>The enemy ground armies per owner of the decisions within the counter-attack window.</summary>
    private readonly Queue<(int Tick, IReadOnlyDictionary<int, int> Armies)> _enemyArmies = new();
    private readonly Dictionary<Point, int> _unreachableTicks = [];
    private readonly Dictionary<Point, int> _defendedRouteTicks = [];

    /// <summary>The enemy ground armies per owner of the current decision, on the scale of the own army's strength.</summary>
    private IReadOnlyDictionary<int, int> _currentArmies = new Dictionary<int, int>();

    /// <summary>The enemy ground armies per owner of the current decision, independent of the own army.</summary>
    private IReadOnlyDictionary<int, int> _observedArmies = new Dictionary<int, int>();

    /// <summary>The army size at which the army attacks without the enemy army factor.</summary>
    private readonly int _armyLimitUnits;

    /// <summary>The fewest units with which the army attacks, at most the army limit.</summary>
    private readonly int _minimumUnits;
    private AiPathCostMap? _reach;

    /// <summary>The tiles an amphibious fighter of the faction reaches from the same start, or null without one.</summary>
    private AiPathCostMap? _crossingReach;
    private int _reachTick;

    /// <summary>Creates the decision.</summary>
    /// <param name="armyLimitUnits">
    /// The army size at which the army stops growing, <see cref="ArmyLimitUnits"/> or less at a lower skill level.
    /// </param>
    /// <param name="minimumUnits">
    /// The fewest units with which the army attacks, <see cref="MinimumUnits"/> or more for a defensive configuration.
    /// </param>
    internal AttackDecision(int armyLimitUnits = ArmyLimitUnits, int minimumUnits = MinimumUnits)
    {
        _armyLimitUnits = armyLimitUnits;
        _minimumUnits = Math.Min(minimumUnits, armyLimitUnits);
    }

    /// <summary>Gets the estimated ground armies per owner of the current decision.</summary>
    internal IReadOnlyDictionary<int, int> EnemyArmies => _currentArmies;

    /// <summary>Gets the estimated ground army of every enemy together in the current decision.</summary>
    internal int EnemyArmy => _currentArmies.Values.Sum();

    /// <summary>Gets the estimated ground army of one enemy in the current decision.</summary>
    /// <param name="ownerId">The enemy player.</param>
    /// <returns>The strength of its remembered armed ground units.</returns>
    internal int EnemyArmyOf(int ownerId) => _currentArmies.GetValueOrDefault(ownerId);

    /// <summary>Gets the strongest estimated ground army of one enemy within the counter-attack window.</summary>
    /// <param name="ownerId">The enemy player.</param>
    /// <returns>The strength, zero before the first decision.</returns>
    internal int EnemyArmyPeakOf(int ownerId) =>
        _enemyArmies.Count == 0 ? 0 : _enemyArmies.Max(sample => sample.Armies.GetValueOrDefault(ownerId));

    /// <summary>Gets whether one enemy's army fell far enough within the window for a counter-attack.</summary>
    /// <param name="ownerId">The enemy player.</param>
    /// <returns>True when its army fell by at least <see cref="CounterAttackDropPercent"/> %.</returns>
    internal bool IsEnemyArmyBroken(int ownerId)
    {
        int peak = EnemyArmyPeakOf(ownerId);
        return peak > 0 && (long)_observedArmies.GetValueOrDefault(ownerId) * 100 <= (long)peak * (100 - CounterAttackDropPercent);
    }

    /// <summary>Sums the remembered enemy ground units per owner that stand by to defend their owner.</summary>
    /// <remarks>
    /// A unit remembered at a current position within <see cref="AllySupport.ThreatRadiusInTiles"/> of a structure of
    /// a third player, who is neither its owner's ally nor this player, fights that player and is left out: an enemy
    /// that is fighting another one does not defend its camp with that army. With one enemy no unit is left out.
    /// </remarks>
    /// <param name="context">The current decision.</param>
    /// <returns>The strength against ground targets per owner.</returns>
    internal static Dictionary<int, int> DefendingArmies(DecisionContext context)
    {
        var armies = new Dictionary<int, int>();
        foreach ((RememberedUnit unit, bool isEngaged) in FindGroundUnits(context))
        {
            armies[unit.OwnerId] = armies.GetValueOrDefault(unit.OwnerId) +
                (isEngaged ? 0 : CombatPower.Of(unit, againstAir: false));
        }

        return armies;
    }

    /// <summary>Rates the remembered enemy ground units per owner that defend their owner, against the own army.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="army">The own army.</param>
    /// <param name="armyPower">The strength of the army, on whose scale the armies are rated.</param>
    /// <returns>The strength per owner.</returns>
    internal static Dictionary<int, int> RateDefendingArmies(DecisionContext context, CombatForce army, int armyPower)
    {
        var forces = new Dictionary<int, CombatForce>();
        foreach ((RememberedUnit unit, bool isEngaged) in FindGroundUnits(context))
        {
            if (!forces.TryGetValue(unit.OwnerId, out CombatForce? force))
            {
                forces[unit.OwnerId] = force = new CombatForce();
            }

            if (!isEngaged)
            {
                force.Add(unit);
            }
        }

        return forces.ToDictionary(entry => entry.Key, entry => Rate(army, armyPower, entry.Value));
    }

    /// <summary>Rates defenders on the scale of the army's strength, each side rated against the other.</summary>
    /// <remarks>
    /// The army's strength depends on what it fights, so that one number for the army is compared with the defense of
    /// every place: the defense is scaled so that the army beats it by a ratio exactly when <see cref="CombatForce.Compare"/>
    /// says so.
    /// </remarks>
    /// <param name="army">The own army.</param>
    /// <param name="armyPower">The strength of the army against unarmored vehicles.</param>
    /// <param name="defenders">The defenders.</param>
    /// <returns>The defense; the defenders' own strength without an army.</returns>
    internal static int Rate(CombatForce army, int armyPower, CombatForce defenders)
    {
        BattleBalance balance = CombatForce.Compare(army, defenders);
        if (armyPower == 0)
        {
            return balance.Enemy;
        }

        if (balance.Own == 0)
        {
            return balance.Enemy == 0 ? 0 : int.MaxValue;
        }

        return (int)Math.Min(int.MaxValue, (long)balance.Enemy * armyPower / balance.Own);
    }

    /// <summary>Finds the remembered enemy ground units and whether they fight a third player.</summary>
    /// <remarks>
    /// Whether the owner of a structure is a third player is decided by the alliances of the match, not by the lobby
    /// teams: two players who allied during the match no longer fight each other, and partners who broke their
    /// alliance do.
    /// </remarks>
    private static List<(RememberedUnit Unit, bool IsEngaged)> FindGroundUnits(DecisionContext context)
    {
        (Point Tile, int OwnerId)[] structures =
        [
            .. context.WorldModel.EnemyStructures.Select(structure =>
                (AiGeometry.GetTile(structure.Position), structure.OwnerId)),
            .. context.World.AlliedStructureObservations.Select(structure =>
                (AiGeometry.GetTile(structure.Position), structure.OwnerId)),
        ];

        var units = new List<(RememberedUnit Unit, bool IsEngaged)>();
        foreach (RememberedUnit unit in context.WorldModel.EnemyUnits.OrderBy(unit => unit.Id))
        {
            if (unit.Kind == ProductionProductKind.Aircraft)
            {
                continue;
            }

            Point tile = AiGeometry.GetTile(unit.Position);
            bool isEngaged = !unit.IsPositionStale && structures.Any(structure =>
                !context.World.AreAllied(structure.OwnerId, unit.OwnerId) &&
                Distance(structure.Tile, tile) <= AllySupport.ThreatRadiusInTiles);
            units.Add((unit, isEngaged));
        }

        return units;
    }

    /// <summary>Records the enemies' estimated ground armies of the current decision.</summary>
    /// <param name="tick">The tick of the current decision.</param>
    /// <param name="enemyArmies">The strength of the defending enemy ground units per owner.</param>
    /// <param name="ratedArmies">
    /// The same armies on the scale of the own army's strength, or null to use <paramref name="enemyArmies"/>.
    /// </param>
    internal void Observe(int tick, IReadOnlyDictionary<int, int> enemyArmies,
        IReadOnlyDictionary<int, int>? ratedArmies = null)
    {
        _observedArmies = enemyArmies;
        _currentArmies = ratedArmies ?? enemyArmies;
        _enemyArmies.Enqueue((tick, enemyArmies));
        while (_enemyArmies.Peek().Tick < tick - CounterAttackWindowTicks)
        {
            _enemyArmies.Dequeue();
        }
    }

    /// <summary>Leaves out a tile the combat manager found no ground path to, for a while.</summary>
    /// <param name="tile">The tile.</param>
    /// <param name="tick">The tick of the current decision.</param>
    internal void MarkUnreachable(Point tile, int tick) => _unreachableTicks[tile] = tick;

    /// <summary>Checks whether a tile was found unreachable a short while ago.</summary>
    /// <param name="tile">The tile.</param>
    /// <param name="tick">The tick of the current decision.</param>
    /// <returns>True while the tile is left out.</returns>
    internal bool IsUnreachable(Point tile, int tick) =>
        _unreachableTicks.TryGetValue(tile, out int markTick) && tick - markTick < UnreachableRestTicks;

    /// <summary>Leaves out a place whose route passes too many towers, for a while.</summary>
    /// <param name="tile">The place.</param>
    /// <param name="tick">The tick of the current decision.</param>
    internal void MarkRouteDefended(Point tile, int tick) => _defendedRouteTicks[tile] = tick;

    /// <summary>Checks whether a place was left out a short while ago because of the towers on its route.</summary>
    /// <param name="tile">The place.</param>
    /// <param name="tick">The tick of the current decision.</param>
    /// <returns>True while the place is left out.</returns>
    internal bool IsRouteDefended(Point tile, int tick) =>
        _defendedRouteTicks.TryGetValue(tile, out int markTick) && tick - markTick < DefendedRouteRestTicks;

    /// <summary>Measures, at most once a minute, which tiles the army can reach on the ground and across water.</summary>
    /// <remarks>
    /// A unit standing between buildings reaches only its pocket, and with that reach every place of the map looked
    /// unreachable: no candidate, no rally and therefore no army for the whole match, as on MLTI_05 with an infantry
    /// unit in the camp that reached a single tile. The first unit that reaches at least <see cref="MinimumReachTiles"/>
    /// counts, and otherwise the one that reaches the most.
    /// </remarks>
    /// <param name="world">The world view of the current decision.</param>
    /// <param name="pathfinders">The own ground units whose reach may count, best first; none keeps the last measurement.</param>
    internal void MeasureReach(AiWorldView world, IEnumerable<AiMobileObservation> pathfinders)
    {
        if (_reach is not null && world.CurrentTick - _reachTick <= ReachRefreshTicks)
        {
            return;
        }

        AiSpatialQueries spatial = world.CreateSpatialQueries(ignoreFogOfWar: true);
        var whole = new Rectangle(0, 0, world.MapView.WidthInTiles, world.MapView.HeightInTiles);
        (AiPathCostMap? Reach, Point Start, int Tiles) best = (null, default, 0);
        foreach (AiMobileObservation pathfinder in pathfinders.Take(MaximumPathfinders))
        {
            // A unit on an unusable tile measures nothing.
            Point start = AiGeometry.GetCell(pathfinder.Position);
            AiPathCostMap reach = spatial.FindPathCosts(pathfinder.DefinitionId, start, int.MaxValue);
            int tiles = reach.GetCost(start) is null ? 0 : reach.GetReachedAnchors(whole).Count();
            if (tiles > best.Tiles)
            {
                best = (reach, start, tiles);
            }

            if (tiles >= MinimumReachTiles)
            {
                break;
            }
        }

        if (best.Reach is not null)
        {
            _reach = best.Reach;
            _crossingReach = UnitMovement.AmphibiousDefinitionId(world.Faction) is int amphibious
                ? spatial.FindPathCosts(amphibious, best.Start, int.MaxValue)
                : null;
            _reachTick = world.CurrentTick;
        }
    }

    /// <summary>
    /// Checks that a tile was not found unreachable lately and lies within the measured reach on the ground or across
    /// water, or that nothing has been measured yet.
    /// </summary>
    /// <param name="context">The current decision.</param>
    /// <param name="tile">The tile.</param>
    /// <returns>True when the army may go there.</returns>
    internal bool IsAllowed(DecisionContext context, Point tile) =>
        IsOnGround(context, tile) || !IsUnreachable(tile, context.CurrentTick) && _crossingReach is not null &&
        CombatRoute.FindReachable(_crossingReach, context.World.MapView, tile) is not null;

    /// <summary>
    /// Checks that a tile was not found unreachable lately and lies within the measured reach on the ground, or that
    /// nothing has been measured yet.
    /// </summary>
    /// <param name="context">The current decision.</param>
    /// <param name="tile">The tile.</param>
    /// <returns>True when the army may go there without crossing water.</returns>
    internal bool IsOnGround(DecisionContext context, Point tile) =>
        !IsUnreachable(tile, context.CurrentTick) &&
        (_reach is null || CombatRoute.FindReachable(_reach, context.World.MapView, tile) is not null);

    /// <summary>Converts the measured ground path cost to whole tiles, including diagonal movement.</summary>
    internal int? TravelTiles(DecisionContext context, Point target) =>
        _reach is not null && CombatRoute.FindReachable(_reach, context.World.MapView, target) is Point end
            ? (_reach.GetCost(end) + 9) / 10 : null;

    /// <summary>Finds the places the army can reach and attack, ordered by enemy structure identifier.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="home">The own headquarters tile, from which distances count.</param>
    /// <param name="army">The own army.</param>
    /// <param name="armyPower">The strength of the army, on whose scale the defense is rated.</param>
    /// <returns>The candidates on the ground, or those across water while none is on the ground.</returns>
    internal IReadOnlyList<AttackCandidate> FindCandidates(DecisionContext context, Point home, CombatForce army,
        int armyPower)
    {
        AttackCandidate[] candidates = [.. FindAllowedCandidates(context, home, army, armyPower)];
        AttackCandidate[] onGround = [.. candidates.Where(candidate => IsOnGround(context, candidate.Tile))];
        return onGround.Length > 0 ? onGround : candidates;
    }

    /// <summary>Finds the places the army can reach on the ground or across water.</summary>
    private List<AttackCandidate> FindAllowedCandidates(DecisionContext context, Point home, CombatForce army,
        int armyPower)
    {
        RememberedStructure[] structures = [.. context.WorldModel.EnemyStructures.OrderBy(structure => structure.Id)];
        RememberedUnit[] units = [.. context.WorldModel.EnemyUnits.OrderBy(unit => unit.Id)];
        var candidates = new List<AttackCandidate>();
        foreach (RememberedStructure structure in structures)
        {
            Point tile = AiGeometry.GetTile(structure.Position);
            if (IsAllowed(context, tile))
            {
                int value = structures.Where(other => IsNear(other.Position, tile, Squad.ClearRadiusInTiles))
                    .Sum(other => ValueOf(other.DefinitionId, UnpricedStructureValue));
                candidates.Add(new AttackCandidate(tile, structure.OwnerId, value,
                    Rate(army, armyPower, DefendersAt(structures, units, tile)), Distance(tile, home)));
            }
        }

        foreach (EnemyStartPosition start in context.WorldModel.EnemyStarts
                     .Where(start => start.Status == StartPositionStatus.Occupied))
        {
            RememberedUnit[] present = [.. units.Where(unit => !unit.IsPositionStale &&
                IsNear(unit.Position, start.Tile, Squad.ClearRadiusInTiles))];
            if (present.Length == 0 || !IsAllowed(context, start.Tile) ||
                structures.Any(structure => IsNear(structure.Position, start.Tile, Squad.ClearRadiusInTiles)))
            {
                continue;
            }

            int value = present.Sum(unit => ValueOf(unit.DefinitionId, 1));
            candidates.Add(new AttackCandidate(start.Tile, start.PlayerId, value,
                Rate(army, armyPower, DefendersAt(structures, units, start.Tile)), Distance(start.Tile, home)));
        }

        return candidates;
    }

    /// <summary>Decides whether the army attacks now, and where.</summary>
    /// <param name="candidates">The places the army can attack.</param>
    /// <param name="armyPower">The strength of the army.</param>
    /// <param name="armyUnits">The number of units in the army.</param>
    /// <param name="idleResources">The resources no running production order needs.</param>
    /// <param name="superiority">How many times the defense the army has to reach.</param>
    /// <param name="alliedArmy">Where the allied army fights, whose nearest beaten place comes first, or null.</param>
    /// <param name="isCampLost">Whether the player has lost its camp, so that its army attacks at once.</param>
    /// <param name="isWorthwhile">
    /// Whether the forecast of a sortie against a candidate pays now (<see cref="SortieForecast"/>), or null to compare
    /// the strength with the superiority alone. With it, every candidate of the nearest enemy that the army outmatches
    /// and beats with the superiority is tried in the order of <see cref="Best"/>, and the rule of the full army is
    /// left out. Superiority and enemy army factor stay, because the forecast was fitted on sorties that met both: no
    /// recorded sortie departed below the squad's retreat ratio or against an enemy army stronger than half the army.
    /// </param>
    /// <param name="canPursue">Whether a recent defense left time for a profitable follow-up.</param>
    /// <returns>The place and the reason, or null when the army keeps waiting.</returns>
    internal (AttackCandidate Target, string Reason)? Choose(IReadOnlyList<AttackCandidate> candidates,
        int armyPower, int armyUnits, int idleResources, double superiority, Point? alliedArmy = null,
        bool isCampLost = false, Func<AttackCandidate, bool>? isWorthwhile = null,
        Func<AttackCandidate, bool>? canPursue = null)
    {
        if (candidates.Count == 0)
        {
            return null;
        }

        // Without a camp nothing is left to wait for: the units can only fight.
        if (isCampLost && armyUnits > 0)
        {
            return (Weakest(ByNearestOwner(candidates).First()), "lastStand");
        }

        if (armyUnits < _minimumUnits)
        {
            return null;
        }

        // Only the army of a place's owner defends it, so the factor weighs that army alone.
        AttackCandidate[] outmatched = [.. candidates.Where(candidate =>
            armyPower >= EnemyArmyFactor * EnemyArmyOf(candidate.OwnerId))];
        if (alliedArmy is Point allies && outmatched
                .Where(candidate => armyPower >= superiority * candidate.Defense)
                .OrderBy(candidate => Distance(candidate.Tile, allies))
                .ThenBy(candidate => candidate.Tile.Y)
                .ThenBy(candidate => candidate.Tile.X)
                .FirstOrDefault() is { } joint)
        {
            return (joint, "allies");
        }

        foreach (AttackCandidate[] owned in ByNearestOwner(outmatched))
        {
            if (isWorthwhile is not null)
            {
                if (InBestOrder(owned).FirstOrDefault(candidate =>
                        armyPower >= superiority * candidate.Defense && isWorthwhile(candidate)) is { } worthwhile)
                {
                    return (worthwhile, "forecast");
                }

                continue;
            }

            AttackCandidate best = Best(owned);
            if (armyPower >= superiority * best.Defense)
            {
                return (best, "superior");
            }
        }

        foreach (AttackCandidate[] owned in ByNearestOwner([.. candidates.Where(candidate =>
                     IsEnemyArmyBroken(candidate.OwnerId))]))
        {
            AttackCandidate weakened = Best(owned);
            if (armyPower >= weakened.Defense)
            {
                return (weakened, "counterAttack");
            }
        }

        // A squad retreats from an enemy stronger than its retreat ratio allows, so a full army that attacked a place it
        // does not beat turned back at the first contact.
        AttackCandidate[] beaten = [.. candidates.Where(candidate => armyPower >= superiority * candidate.Defense)];
        if (beaten.Length == 0)
        {
            return null;
        }

        if (canPursue is not null && beaten.Where(candidate =>
                candidate.Value > 0 && armyPower >= EnemyArmyOf(candidate.OwnerId))
            .OrderBy(candidate => candidate.Distance).ThenByDescending(candidate => candidate.Value)
            .FirstOrDefault(canPursue) is { } exposed)
        {
            return (exposed, "pursuit");
        }

        // With the forecast a full army waits as well: the forecast tried every candidate it outmatches, and the full
        // armies that attacked a place it would have rejected destroyed two fifths of the value they lost.
        AttackCandidate[] beatenAndOutmatched = [.. beaten.Where(outmatched.Contains)];
        if (isWorthwhile is null && beatenAndOutmatched.Length > 0 &&
            (armyUnits >= FullArmyUnits || idleResources > IdleResourcesLimit))
        {
            return (Weakest(ByNearestOwner(beatenAndOutmatched).First()), "fullArmy");
        }

        return armyUnits >= _armyLimitUnits ? (Weakest(ByNearestOwner(beaten).First()), "armyLimit") : null;
    }

    /// <summary>Gets the candidate toward which the army gathers while it waits.</summary>
    /// <remarks>The best candidate of the nearest enemy, which the army attacks first. With one enemy it is the best
    /// candidate.</remarks>
    /// <param name="candidates">The nonempty candidates.</param>
    /// <returns>The candidate.</returns>
    internal static AttackCandidate RallyCandidate(IReadOnlyList<AttackCandidate> candidates) =>
        Best(ByNearestOwner(candidates).First());

    /// <summary>Groups candidates by their owner, the owner of the nearest candidate first.</summary>
    /// <remarks>
    /// With several enemies the nearest one comes first: its army is the one that meets the squad on its way and
    /// threatens the camp, while an army sent across the map passes the others. Ties go to the lower owner.
    /// </remarks>
    /// <param name="candidates">The candidates.</param>
    /// <returns>One group per owner, each in the order of the candidates.</returns>
    private static IEnumerable<AttackCandidate[]> ByNearestOwner(IReadOnlyList<AttackCandidate> candidates) =>
        candidates
            .GroupBy(candidate => candidate.OwnerId)
            .OrderBy(owned => owned.Min(candidate => candidate.Distance))
            .ThenBy(owned => owned.Key)
            .Select(owned => owned.ToArray());

    /// <summary>Gets the candidate with the lowest defense per value, then the nearest.</summary>
    /// <param name="candidates">The nonempty candidates.</param>
    /// <returns>The best candidate.</returns>
    internal static AttackCandidate Best(IReadOnlyList<AttackCandidate> candidates) => InBestOrder(candidates).First();

    /// <summary>Orders candidates by their defense per value, then the nearest first.</summary>
    /// <param name="candidates">The candidates.</param>
    /// <returns>The candidates, the best first.</returns>
    private static IEnumerable<AttackCandidate> InBestOrder(IReadOnlyList<AttackCandidate> candidates) =>
        candidates
            .OrderBy(candidate => (long)candidate.Defense * 1000 / Math.Max(1, candidate.Value))
            .ThenBy(candidate => candidate.Distance)
            .ThenBy(candidate => candidate.Tile.Y)
            .ThenBy(candidate => candidate.Tile.X);

    /// <summary>Gets the candidate with the lowest defense, then the nearest.</summary>
    private static AttackCandidate Weakest(IReadOnlyList<AttackCandidate> candidates) =>
        candidates
            .OrderBy(candidate => candidate.Defense)
            .ThenBy(candidate => candidate.Distance)
            .ThenBy(candidate => candidate.Tile.Y)
            .ThenBy(candidate => candidate.Tile.X)
            .First();

    /// <summary>Rates the defenders of a place together with the armed structures its route passes.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="tile">The place.</param>
    /// <param name="passedTowers">The armed structures the route passes outside the place's clear radius.</param>
    /// <param name="army">The own army.</param>
    /// <param name="armyPower">The strength of the army, on whose scale the defense is rated.</param>
    /// <returns>The defense on the way and at the place.</returns>
    internal static int RateWithRoute(DecisionContext context, Point tile, IReadOnlyList<RememberedStructure> passedTowers,
        CombatForce army, int armyPower)
    {
        CombatForce defenders = DefendersAt([.. context.WorldModel.EnemyStructures.OrderBy(structure => structure.Id)],
            [.. context.WorldModel.EnemyUnits.OrderBy(unit => unit.Id)], tile);
        foreach (RememberedStructure tower in passedTowers)
        {
            defenders.Add(tower);
        }

        return Rate(army, armyPower, defenders);
    }

    /// <summary>Gathers the armed structures within the clear radius and the armed units within the defense radius.</summary>
    private static CombatForce DefendersAt(IReadOnlyList<RememberedStructure> structures,
        IReadOnlyList<RememberedUnit> units, Point tile)
    {
        var defenders = new CombatForce();
        foreach (RememberedStructure structure in structures.Where(structure =>
                     IsNear(structure.Position, tile, Squad.ClearRadiusInTiles)))
        {
            defenders.Add(structure);
        }

        foreach (RememberedUnit unit in units.Where(unit => IsNear(unit.Position, tile, DefenseRadiusInTiles)))
        {
            defenders.Add(unit);
        }

        return defenders;
    }

    /// <summary>Gets the price of a product, or a fallback for one that cannot be produced.</summary>
    private static int ValueOf(int definitionId, int fallback) =>
        ProductionDefinitionCatalog.TryGet(definitionId, out ProductionDefinition? product) ? product.Cost : fallback;

    /// <summary>Checks whether a position lies within a radius of a tile.</summary>
    private static bool IsNear(FixedVector2 position, Point tile, int radius) =>
        SquadTargeting.SquaredDistance(AiGeometry.GetTile(position), tile) <= radius * radius;

    /// <summary>Gets the Chebyshev distance between two tiles.</summary>
    private static int Distance(Point first, Point second) =>
        Math.Max(Math.Abs(first.X - second.X), Math.Abs(first.Y - second.Y));
}
