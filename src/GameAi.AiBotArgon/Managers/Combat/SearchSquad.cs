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
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.Combat;

/// <summary>What a search squad is doing.</summary>
internal enum SearchSquadState
{
    /// <summary>The squad drives to its target or waits for one.</summary>
    Searching,

    /// <summary>The squad attacks the enemies around it.</summary>
    Fighting,

    /// <summary>The squad drives home, away from a stronger enemy.</summary>
    Retreating,
}

/// <summary>A small part of the army that searches the map for the last enemies and destroys what it meets.</summary>
/// <remarks>
/// The squad drives straight to the target <see cref="EliminationSearch"/> gives it. It attacks the enemies within
/// the engagement radius, or else within the awareness radius, with the targeting of <see cref="Squad"/>, as long as
/// a member can damage one of them. Below <see cref="Squad.RetreatRatio"/> of the strength of the enemies around it,
/// it gives up its target and drives home until no armed enemy is around it any more. A squad whose center stays
/// within <see cref="ProgressTiles"/> of one spot for <see cref="StuckTicks"/> while it searches is stuck, and the
/// search gives its target up.
/// </remarks>
internal sealed class SearchSquad
{
    /// <summary>How long a searching squad may make no progress before it is stuck: thirty seconds.</summary>
    private const int StuckTicks = 30 * GameRules.TicksPerSecond;

    /// <summary>How far the squad's center has to move to count as progress.</summary>
    private const int ProgressTiles = 2;

    private readonly HashSet<Guid> _members;
    private readonly SquadOrders _orders = new();
    private Point _progressTile;
    private int _progressTick;

    /// <summary>Creates a squad without a target.</summary>
    /// <param name="id">The number of the squad, unique within the match.</param>
    /// <param name="members">The units of the squad.</param>
    internal SearchSquad(int id, IEnumerable<Guid> members)
    {
        Id = id;
        _members = [.. members];
    }

    /// <summary>Gets the number of the squad, unique within the match.</summary>
    internal int Id { get; }

    /// <summary>Gets the units of the squad.</summary>
    internal IReadOnlySet<Guid> Members => _members;

    /// <summary>Gets what the squad is doing.</summary>
    internal SearchSquadState State { get; private set; } = SearchSquadState.Searching;

    /// <summary>Gets where the squad drives, or null while it has no target.</summary>
    internal SearchTarget? Target { get; private set; }

    /// <summary>Gets whether the squad made no progress toward its target for a while.</summary>
    internal bool IsStuck { get; private set; }

    /// <summary>Gets the average tile of the members, measured in the current decision.</summary>
    internal Point Center { get; private set; }

    /// <summary>Gets the squad's strength, measured in the current decision.</summary>
    internal int OwnPower { get; private set; }

    /// <summary>Gets the strength of the enemies around the squad, measured in the current decision.</summary>
    internal int EnemyPower { get; private set; }

    /// <summary>Adds a unit to the squad.</summary>
    /// <param name="unitId">The unit.</param>
    internal void Add(Guid unitId) => _members.Add(unitId);

    /// <summary>Removes the members that the combat manager no longer owns.</summary>
    /// <param name="owned">The units the combat manager owns.</param>
    internal void KeepOnly(IEnumerable<Guid> owned) => _members.IntersectWith(owned);

    /// <summary>Gives the squad a new target, or none, and lets its next move order go out at once.</summary>
    /// <param name="target">The target, or null.</param>
    /// <param name="tick">The tick of the current decision.</param>
    internal void Assign(SearchTarget? target, int tick)
    {
        Target = target;
        IsStuck = false;
        _progressTile = Center;
        _progressTick = tick;
        _orders.ResetMove();
    }

    /// <summary>Measures the squad's center and the strength of both sides.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="members">The living members, ordered by identifier.</param>
    internal void Measure(DecisionContext context, IReadOnlyList<AiMobileObservation> members)
    {
        Center = new Point((int)members.Average(unit => AiGeometry.GetTile(unit.Position).X),
            (int)members.Average(unit => AiGeometry.GetTile(unit.Position).Y));
        (OwnPower, EnemyPower) = CombatForce.Compare(CombatForce.Of(members),
            BattleEstimate.EnemiesAround(context.WorldModel, Center));
    }

    /// <summary>Runs the squad for one decision, after <see cref="Measure"/>.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="members">The living members, ordered by identifier.</param>
    /// <param name="home">The own headquarters tile, to which the squad retreats.</param>
    internal void Update(DecisionContext context, IReadOnlyList<AiMobileObservation> members, Point home)
    {
        bool isOutmatched = EnemyPower > 0 && OwnPower < Squad.RetreatRatio * EnemyPower;
        if (isOutmatched || State == SearchSquadState.Retreating && EnemyPower > 0)
        {
            Enter(SearchSquadState.Retreating, context.CurrentTick);
            Target = null;
            _orders.Move(context, members, home);
            return;
        }

        IReadOnlyList<SquadTarget> candidates = SquadTargeting.FindCandidates(context.World, Center, members);
        if (!CanAttack(members, candidates))
        {
            candidates = SquadTargeting.FindCandidates(context.World, Center, members, SquadTargeting.AwarenessRadiusInTiles);
        }

        if (CanAttack(members, candidates))
        {
            Enter(SearchSquadState.Fighting, context.CurrentTick);
            _orders.Attack(context, members, candidates);
            return;
        }

        Enter(SearchSquadState.Searching, context.CurrentTick);
        if (Target is not { } target)
        {
            return;
        }

        _orders.Move(context, members, target.Tile);
        if (Distance(Center, _progressTile) > ProgressTiles)
        {
            _progressTile = Center;
            _progressTick = context.CurrentTick;
        }

        IsStuck = context.CurrentTick - _progressTick > StuckTicks;
    }

    /// <summary>Enters a state, lets the next move order go out at once and restarts the progress check.</summary>
    private void Enter(SearchSquadState state, int tick)
    {
        if (State == state)
        {
            return;
        }

        State = state;
        _progressTile = Center;
        _progressTick = tick;
        _orders.ResetMove();
    }

    /// <summary>Checks whether a member can damage one of the candidates.</summary>
    private static bool CanAttack(IReadOnlyList<AiMobileObservation> members, IReadOnlyList<SquadTarget> candidates) =>
        candidates.Count > 0 && members.Any(member => SquadTargeting.ChooseFor(member, candidates) is not null);

    /// <summary>Gets the Chebyshev distance between two tiles.</summary>
    private static int Distance(Point first, Point second) =>
        Math.Max(Math.Abs(first.X - second.X), Math.Abs(first.Y - second.Y));
}
