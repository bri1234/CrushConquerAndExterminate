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

using GameAi.AiBotArgon.Perception;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Enums;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.CampDefense;

/// <summary>Coordinates attacks on strong enemies and remembers when defenders must avoid their weapon ranges.</summary>
internal sealed class StrongEnemyEngagements
{
    /// <summary>How many average defenders a bunker reward outweighs to count as strong.</summary>
    private const int StrongEnemyDefenders = 8;

    /// <summary>The tiles beyond an avoided strong enemy's weapon range within which defenders keep away from it.</summary>
    private const int AvoidanceMarginInTiles = 2;

    /// <summary>The distance from a strong enemy within which the fit defenders gather to attack it together.</summary>
    private const int StrongEnemyGatherRadiusInTiles = 24;

    /// <summary>
    /// The share of a strong enemy's hit points its attackers have to destroy, by the duel, before they start the attack.
    /// </summary>
    private const int EngagementMarginPercent = 150;

    /// <summary>
    /// The share of the starting share an attack on a strong enemy keeps up with, in percent: 150 % at the start, 100 %
    /// from then on, and two thirds of the bare estimate after a start without the margin.
    /// </summary>
    private const int EngagementHoldPercent = 67;

    /// <summary>How long an attack on a strong enemy outlasts the enemy's absence from the camp's targets: three seconds.</summary>
    private const int EngagementMemoryTicks = 3 * GameRules.TicksPerSecond;

    /// <summary>The strong enemies of the threats, as bunker rewards are.</summary>
    private HashSet<Guid> _strongEnemies = [];

    /// <summary>The defenders that attack each strong enemy they destroy together.</summary>
    private Dictionary<Guid, HashSet<Guid>> _strongEnemyFighters = [];

    /// <summary>The strong enemies the defenders keep away from: those they would not destroy, and those the towers destroy alone.</summary>
    private HashSet<Guid> _avoidedEnemies = [];

    /// <summary>The attacks on strong enemies: the last tick each was on and the share of hit points it started with.</summary>
    private readonly Dictionary<Guid, (int Tick, int StartPercent)> _engagements = [];

    /// <summary>The tiles of the avoided strong enemies and the distance within which defenders keep away from them.</summary>
    private (Point Tile, int Radius)[] _avoidedZones = [];
    private readonly DefenderRecovery _recovery;

    /// <summary>Creates engagement tracking with the camp's defender fitness rules.</summary>
    internal StrongEnemyEngagements(DefenderRecovery recovery) => _recovery = recovery;

    /// <summary>Gets the strong enemies found in the current threats.</summary>
    internal IReadOnlySet<Guid> EnemyIds => _strongEnemies;

    /// <summary>Gets the strong enemies the camp currently avoids.</summary>
    internal IReadOnlySet<Guid> AvoidedEnemyIds => _avoidedEnemies;

    /// <summary>Checks whether a defender participates in the coordinated attack on an enemy.</summary>
    internal bool IsFighter(Guid enemyId, Guid unitId) =>
        _strongEnemyFighters.TryGetValue(enemyId, out HashSet<Guid>? fighters) && fighters.Contains(unitId);

    /// <summary>Finds the strong enemies of the threats and those the defenders avoid.</summary>
    /// <remarks>
    /// A bunker reward has 10000 hit points and outweighs dozens of defenders. Defenders that drove at it one at a
    /// time, as they were produced or reassigned, died one at a time: in the lost runs of B6 the rewards destroyed 65 %
    /// of Argon's losses at Extreme while taking little damage. A strong enemy is therefore attacked only by the fit
    /// defenders within <see cref="StrongEnemyGatherRadiusInTiles"/> of it, all of them at once and beyond their leash,
    /// and only while they destroy it together with the towers that reach it, by <see cref="StrongEnemyDuel"/>, which
    /// counts the drive of the distant ones. Otherwise the defenders keep away from it: its approach is given up, and no
    /// defender waits or fights within its reach, until enough of them stand around it. They keep away as well while
    /// the towers that reach it destroy it alone, which a reward hardly damages. Counting only the defenders
    /// within their leash, as for other enemies, never let the camp attack: the defenders that kept away from the
    /// enemy were no longer within their leash of it. The attack starts only while the defenders would destroy
    /// <see cref="EngagementMarginPercent"/> of the enemy's hit points and goes on while they destroy all of them:
    /// started at the bare estimate, three of four attacks turned back within ten seconds, after the first shots, and
    /// the defenders drove into the enemy's fire and out again. While one of the camp's structures stands within the
    /// enemy's reach and none of its units does, the attack starts without the margin: the enemy fires at the
    /// structures, not at the defenders, and keeping away leaves it one structure after another (in B7, six runs at
    /// Normal were lost so). The enemy's target itself is not observable. An attack goes on while the defenders destroy
    /// <see cref="EngagementHoldPercent"/> % of the share it started with, and the towers no longer end it. It also
    /// outlasts a short absence of the enemy from the camp's targets (<see cref="EngagementMemoryTicks"/>): an enemy
    /// outside the camp radius counts only in the decisions in which it came nearer. In B9, attacks that started
    /// without the margin turned back within a few decisions, mostly with the same fighters, and absences began every
    /// attack anew with the margin.
    /// </remarks>
    /// <param name="context">The current decision.</param>
    /// <param name="units">The defenders available for orders.</param>
    /// <param name="assignments">The posts held before this decision redistributes defenders.</param>
    /// <param name="threats">The visible and inferred threats of the current decision.</param>
    /// <param name="referenceGroundPower">The strength of an average fit ground defender.</param>
    internal void Update(DecisionContext context, IReadOnlyList<AiMobileObservation> units,
        IReadOnlyDictionary<Guid, DefensePosition> assignments,
        IReadOnlyDictionary<int, CampSectorThreat> threats, int referenceGroundPower)
    {
        HashSet<Guid> previouslyAvoided = _avoidedEnemies;
        HashSet<Guid> previouslyStrong = _strongEnemies;
        _strongEnemies = [];
        _avoidedEnemies = [];
        _strongEnemyFighters = [];
        foreach (Guid ended in _engagements
                     .Where(entry => context.CurrentTick - entry.Value.Tick > EngagementMemoryTicks)
                     .Select(entry => entry.Key).ToArray())
        {
            _engagements.Remove(ended);
        }

        var zones = new List<(Point Tile, int Radius)>();
        AiStructureObservation[] towers = [.. context.World.OwnStructureObservations
            .Where(structure => structure.State == StructureState.Operational &&
                BuildingDefinitionCatalog.TryGet(structure.DefinitionId, out BuildingDefinition? building) &&
                building.Family == BuildingFamily.Tower)];
        foreach (CampTarget target in CampTarget.FindTargets(threats).Values)
        {
            if (target.Unit is not { } enemy || !IsStrong(enemy, referenceGroundPower))
            {
                continue;
            }

            _strongEnemies.Add(enemy.Id);
            AiMobileObservation[] fighters = [.. units.Where(unit => _recovery.IsFitForFrontline(unit) &&
                assignments.ContainsKey(unit.Id) && target.DamageFrom(unit) > 0 &&
                Distance(AiGeometry.GetCell(unit.Position), target.Tile) <= StrongEnemyGatherRadiusInTiles)];
            bool wasEngaged = _engagements.TryGetValue(enemy.Id, out (int Tick, int StartPercent) engagement) &&
                context.CurrentTick - engagement.Tick <= EngagementMemoryTicks;
            bool towersWin = !wasEngaged && StrongEnemyDuel.Estimate(enemy, [], towers).IsWon;
            bool firesAtStructure = FiresAtStructures(context.World, enemy);
            int startPercent = firesAtStructure ? 100 : EngagementMarginPercent;
            DuelOutcome outcome = towersWin ? default : StrongEnemyDuel.Estimate(enemy, fighters, towers,
                wasEngaged ? engagement.StartPercent * EngagementHoldPercent / 100 : startPercent);
            bool isEngaged = !towersWin && outcome.IsWon;
            if (isEngaged)
            {
                _strongEnemyFighters.Add(enemy.Id, [.. fighters.Select(unit => unit.Id)]);
                _engagements[enemy.Id] = (context.CurrentTick, wasEngaged ? engagement.StartPercent : startPercent);
            }
            else
            {
                _engagements.Remove(enemy.Id);
                _avoidedEnemies.Add(enemy.Id);
                zones.Add((target.Tile, ReachOf(enemy) + AvoidanceMarginInTiles));
            }

            if (!previouslyStrong.Contains(enemy.Id) || previouslyAvoided.Contains(enemy.Id) == isEngaged)
            {
                context.World.Decisions.Record(nameof(CampDefenseManager), isEngaged ? "EngageStrongEnemy" : "AvoidStrongEnemy", isEngaged
                        ? "the defenders around the strong enemy destroy it together"
                        : towersWin ? "the towers destroy the strong enemy alone"
                        : "the defenders around the strong enemy would not destroy it together",
                    enemy.Id, values: new Dictionary<string, object?>
                    {
                        ["definitionId"] = enemy.DefinitionId,
                        ["tile"] = target.Tile,
                        ["areaId"] = target.AreaId,
                        ["fighters"] = fighters.Length,
                        ["lostValue"] = outcome.LostValue,
                    });
            }
        }

        _avoidedZones = [.. zones];
    }

    /// <summary>Checks whether one of the camp's structures stands within an enemy's reach and none of its units does.</summary>
    /// <param name="world">The world view of the current decision.</param>
    /// <param name="enemy">The strong enemy.</param>
    /// <returns>True when the enemy has nothing but the camp's structures to fire at.</returns>
    internal static bool FiresAtStructures(AiWorldView world, AiMobileObservation enemy)
    {
        Point tile = AiGeometry.GetCell(enemy.Position);
        int reach = ReachOf(enemy);
        return world.OwnStructureObservations.Any(structure =>
                Distance(AiGeometry.GetTile(structure.Position), tile) <= reach) &&
            !world.OwnUnitObservations.Any(unit => Distance(AiGeometry.GetCell(unit.Position), tile) <= reach);
    }

    /// <summary>Gets the weapon range of an enemy unit in tiles.</summary>
    private static int ReachOf(AiMobileObservation enemy) =>
        CombatLoadoutResolver.TryResolve(enemy.DefinitionId, enemy.PrototypeConfigurationWord,
            out CombatDefinition? combat)
            ? combat.MaximumRangeInPixels / CombatDefinition.PixelsPerTile : 0;

    /// <summary>Checks whether a tile lies within reach of an avoided strong enemy.</summary>
    internal bool IsAvoided(Point tile) =>
        _avoidedZones.Any(zone => Distance(zone.Tile, tile) <= zone.Radius);

    /// <summary>
    /// Checks whether an enemy is a ground unit no factory produces, a bunker reward, that alone outweighs
    /// <see cref="StrongEnemyDefenders"/> average defenders.
    /// </summary>
    /// <remarks>
    /// The strength alone also made a produced vehicle strong against a camp of two infantry, which then kept away from
    /// it instead of fighting it with all its defenders as before. The rules for strong enemies are meant for the
    /// rewards, whose 10000 hit points no produced unit has.
    /// </remarks>
    private static bool IsStrong(AiMobileObservation enemy, int referenceGroundPower) =>
        !enemy.IsAirborne && !ProductionDefinitionCatalog.TryGet(enemy.DefinitionId, out _) &&
        CombatPower.Of(enemy, againstAir: false) >= (long)StrongEnemyDefenders * referenceGroundPower;

    /// <summary>Gets the Chebyshev distance between two unit anchors.</summary>
    private static int Distance(Point first, Point second) =>
        Math.Max(Math.Abs(first.X - second.X), Math.Abs(first.Y - second.Y));
}
